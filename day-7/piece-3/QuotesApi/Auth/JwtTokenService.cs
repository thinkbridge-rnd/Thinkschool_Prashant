using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Domain;

namespace QuotesApi.Auth;

public sealed record AccessToken(string Token, int ExpiresInSeconds);

/// <summary>
/// Mints the API's own tokens: HS256-signed JWT access tokens and opaque refresh tokens.
/// <para>
/// A singleton, so it takes <see cref="IOptionsMonitor{TOptions}"/>: an IOptions value would be frozen
/// for the life of the app, and IOptionsSnapshot cannot be used in a singleton (it is scoped).
/// <list type="bullet">
/// <item>AccessTokenLifetime and AdminEmails are read from <c>CurrentValue</c> for every token, so a
/// change in appsettings.json applies to the next login, without a restart.</item>
/// <item>Issuer, Audience and SigningKey are captured once. The JWT bearer handler that validates the
/// tokens reads them once too (IOptions), so a live change here would mint tokens the API itself
/// rejects. A change to them is logged as "restart required" instead.</item>
/// </list>
/// </para>
/// </summary>
public sealed class JwtTokenService : IDisposable
{
    private readonly IOptionsMonitor<JwtOptions> _options;
    private readonly IClock _clock;
    private readonly ILogger<JwtTokenService> _logger;
    private readonly JwtOptions _startup; // the values the validator also uses
    private readonly SigningCredentials _signingCredentials;
    private readonly IDisposable? _changeSubscription;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenService(IOptionsMonitor<JwtOptions> options, IClock clock, ILogger<JwtTokenService> logger)
    {
        _options = options;
        _clock = clock;
        _logger = logger;
        _startup = options.CurrentValue;
        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(_startup.SigningKeyBytes),
            SecurityAlgorithms.HmacSha256);

        // Change notifications: runs after every configuration reload that touched the Jwt section.
        _changeSubscription = options.OnChange(OnOptionsChanged);
    }

    private void OnOptionsChanged(JwtOptions updated)
    {
        if (updated.Issuer != _startup.Issuer
            || updated.Audience != _startup.Audience
            || updated.SigningKey != _startup.SigningKey)
        {
            // Never log the key itself.
            _logger.LogWarning(
                "Jwt:Issuer, Jwt:Audience or Jwt:SigningKey changed. They take effect after a restart; " +
                "tokens are still issued and validated with the startup values");
        }

        _logger.LogInformation(
            "Jwt settings reloaded: access tokens now last {AccessTokenLifetime}, refresh tokens {RefreshTokenLifetime}, " +
            "{AdminCount} admin email(s)",
            updated.AccessTokenLifetime, updated.RefreshTokenLifetime, updated.AdminEmails.Length);
    }

    public void Dispose() => _changeSubscription?.Dispose();

    /// <summary>Claim holding the refresh-token family (session) the access token belongs to.</summary>
    public const string SessionIdClaim = "sid";

    /// <summary>
    /// Every local access token belongs to a session (refresh-token family), so logout and reuse
    /// detection can revoke it before it expires. That is why sessionId is required.
    /// </summary>
    public AccessToken CreateAccessToken(User user, Guid sessionId)
    {
        var current = _options.CurrentValue; // live: lifetime and admin list
        var issuedAtUtc = _clock.UtcNow;
        var lifetime = current.AccessTokenLifetime;

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(SessionIdClaim, sessionId.ToString())
        };
        // Every local user is an internal caller allowed to write quotes. OAuth style: scopes go in one
        // space-separated "scope" claim (ScopeClaims splits it on the way in).
        claims.Add(new Claim(Scopes.ClaimType, Scopes.QuotesWrite));
        if (current.IsAdmin(user.Email))
            claims.Add(new Claim(Roles.ClaimType, Roles.QuotesAdmin));

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _startup.Issuer,     // fixed: must match the validator
            Audience = _startup.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAtUtc,
            NotBefore = issuedAtUtc,
            Expires = issuedAtUtc.Add(lifetime),
            SigningCredentials = _signingCredentials
        });

        return new AccessToken(token, (int)lifetime.TotalSeconds);
    }

    /// <summary>
    /// An opaque, unguessable token (256 bits from the OS CSPRNG). It carries no claims.
    /// RefreshTokenService stores only its SHA-256 hash and handles rotation and revocation.
    /// </summary>
    public static string CreateRefreshToken() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}
