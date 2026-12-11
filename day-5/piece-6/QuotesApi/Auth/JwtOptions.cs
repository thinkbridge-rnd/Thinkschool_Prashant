using Microsoft.Extensions.Options;

namespace QuotesApi.Auth;

/// <summary>
/// The "Jwt" configuration section, bound with the options pattern (see AuthenticationExtensions):
/// <c>services.AddOptions&lt;JwtOptions&gt;().Bind(configuration.GetSection("Jwt"))</c>.
/// Inject <c>IOptions&lt;JwtOptions&gt;</c>, <c>IOptionsSnapshot&lt;JwtOptions&gt;</c> or
/// <c>IOptionsMonitor&lt;JwtOptions&gt;</c>, never this record directly.
/// <list type="bullet">
/// <item>Issuer, Audience, lifetimes, AdminEmails: appsettings.json (or an environment override).</item>
/// <item>SigningKey: a secret. User secrets in development, a Key Vault reference in an environment
/// variable in production. Never in appsettings*.json (enforced at startup by ConfigurationSecretsGuard).</item>
/// </list>
/// </summary>
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;

    /// <summary>Base64-encoded random key of at least 32 bytes.</summary>
    public string SigningKey { get; init; } = string.Empty;

    /// <summary>How long an access token is valid. In configuration: "00:15:00" (hh:mm:ss).</summary>
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>How long a refresh token is valid. In configuration: "7.00:00:00" (d.hh:mm:ss).</summary>
    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Local users whose tokens carry the Quotes.Admin role (moderators). Configuration, not data
    /// in the Users table, so granting it needs access to the server's settings.
    /// </summary>
    public string[] AdminEmails { get; init; } = [];

    public bool IsAdmin(string email) =>
        AdminEmails.Any(admin => string.Equals(admin.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase));

    public byte[] SigningKeyBytes => Convert.FromBase64String(SigningKey);
}

/// <summary>
/// Runs when the options are first built: at startup (ValidateOnStart), and again after every
/// configuration reload. Startup fails with every problem listed, not just the first.
/// </summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    private const int MinimumKeyBytes = 32; // 256 bits, the minimum for HS256

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
            errors.Add("Jwt:Issuer is required.");
        if (string.IsNullOrWhiteSpace(options.Audience))
            errors.Add("Jwt:Audience is required.");

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            errors.Add("Jwt:SigningKey is missing. For local development run: " +
                "dotnet user-secrets set \"Jwt:SigningKey\" \"<base64 of 32 random bytes>\"");
        }
        else
        {
            var keyBytes = new byte[options.SigningKey.Length];
            if (!Convert.TryFromBase64String(options.SigningKey, keyBytes, out var keyLength))
                errors.Add("Jwt:SigningKey must be a Base64-encoded string.");
            else if (keyLength < MinimumKeyBytes)
                errors.Add($"Jwt:SigningKey must be at least {MinimumKeyBytes} bytes (256 bits) " +
                    $"after Base64 decoding; it is {keyLength} bytes.");
        }

        if (options.AccessTokenLifetime < TimeSpan.FromMinutes(1) || options.AccessTokenLifetime > TimeSpan.FromHours(24))
            errors.Add("Jwt:AccessTokenLifetime must be between 00:01:00 and 1.00:00:00 (1 minute to 24 hours).");

        if (options.RefreshTokenLifetime < TimeSpan.FromDays(1) || options.RefreshTokenLifetime > TimeSpan.FromDays(90))
            errors.Add("Jwt:RefreshTokenLifetime must be between 1.00:00:00 and 90.00:00:00 (1 to 90 days).");

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors.Select(e => "Invalid JWT configuration: " + e));
    }
}
