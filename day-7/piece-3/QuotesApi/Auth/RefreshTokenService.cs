using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Auth;

public sealed record IssuedRefreshToken(string RefreshToken, Guid SessionId);

public sealed record RotatedRefreshToken(User User, string RefreshToken, Guid SessionId);

// Issues, rotates and revokes refresh tokens. Raw tokens are returned to the client
// once and never stored or logged; the database holds only their SHA-256 hashes.
// Scoped (one per request), so it takes IOptionsSnapshot: the Jwt settings are read once per request,
// and a change in appsettings.json applies from the next request without a restart. Within one
// request the value never changes, so issue and rotate always agree on the lifetime.
public sealed class RefreshTokenService
{
    private static readonly EventId ReuseDetectedEvent = new(4001, "RefreshTokenReuseDetected");

    private readonly QuotesDbContext _db;
    private readonly JwtOptions _options;
    private readonly IClock _clock;
    private readonly ILogger<RefreshTokenService> _logger;

    public RefreshTokenService(
        QuotesDbContext db, IOptionsSnapshot<JwtOptions> options, IClock clock, ILogger<RefreshTokenService> logger)
    {
        _db = db;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// SHA-256 is enough here (no BCrypt/salt): the token is 256 random bits, so it
    /// cannot be guessed, and a deterministic hash lets us look the row up directly.
    /// </summary>
    public static string Hash(string rawToken) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    /// <summary>Login: starts a new token family (session) and returns the raw token and the session ID.</summary>
    public async Task<IssuedRefreshToken> IssueAsync(int userId, CancellationToken cancellationToken)
    {
        var rawToken = JwtTokenService.CreateRefreshToken();
        var now = _clock.UtcNow;
        var familyId = Guid.NewGuid();

        _db.RefreshTokens.Add(new RefreshToken(
            userId, Hash(rawToken), familyId, now, now.Add(_options.RefreshTokenLifetime)));
        await _db.SaveChangesAsync(cancellationToken);

        return new IssuedRefreshToken(rawToken, familyId);
    }

    /// <summary>
    /// True while the session still has an unrevoked refresh token. Logout and reuse detection
    /// revoke the whole family, which makes this false, so access tokens from that session stop
    /// working at once instead of at expiry. One indexed lookup (FamilyId) per request.
    /// </summary>
    public Task<bool> IsSessionActiveAsync(Guid sessionId, CancellationToken cancellationToken) =>
        _db.RefreshTokens.AnyAsync(t => t.FamilyId == sessionId && t.RevokedAt == null, cancellationToken);

    /// <summary>
    /// Exchanges a refresh token for a new one in the same family.
    /// Returns null when the token must be rejected (unknown, expired, revoked or reused).
    /// </summary>
    public async Task<RotatedRefreshToken?> RotateAsync(string rawToken, CancellationToken cancellationToken)
    {
        // One span around the whole rotation: its EF queries nest under it, and the outcome tag
        // shows why a refresh was rejected (the 401 response deliberately does not say).
        using var activity = Tracing.Source.StartActivity("rotate-refresh-token");
        var result = await RotateCoreAsync(rawToken, activity, cancellationToken);
        activity?.SetTag("refresh_token.outcome", result.Outcome);
        return result.Rotated;
    }

    private async Task<(RotatedRefreshToken? Rotated, string Outcome)> RotateCoreAsync(
        string rawToken, Activity? activity, CancellationToken cancellationToken)
    {
        var hash = Hash(rawToken);
        var now = _clock.UtcNow;

        // SQL Server, READ COMMITTED: the conditional UPDATE below takes a row lock, so of two
        // concurrent rotations of the same token only one changes a row; the other counts as reuse.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // Token and owner in one query. RefreshTokens.UserId is a foreign key with cascade delete,
        // so a stored token always has its user.
        var found = await _db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Join(_db.Users, t => t.UserId, u => u.Id, (t, u) => new { Token = t, User = u })
            .FirstOrDefaultAsync(cancellationToken);

        if (found is null)
            return (null, "unknown");

        var (stored, user) = (found.Token, found.User);
        activity?.SetTag("user.id", user.Id);

        switch (stored.CheckUsable(now))
        {
            case RefreshTokenStatus.Reused: // it leaked: end the whole session
                await RevokeFamilyAfterReuseAsync(stored, now, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (null, "reused");
            case RefreshTokenStatus.Revoked: // logout
                return (null, "revoked");
            case RefreshTokenStatus.Expired:
                return (null, "expired");
        }

        var newRawToken = JwtTokenService.CreateRefreshToken();
        var newHash = Hash(newRawToken);

        // Conditional update: only succeeds if the token is still unrevoked. If another
        // request rotated it first, 0 rows change and this request counts as a reuse.
        var rotated = await _db.RefreshTokens
            .Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByTokenHash, newHash),
                cancellationToken);

        if (rotated == 0)
        {
            await RevokeFamilyAfterReuseAsync(stored, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (null, "reused");
        }

        _db.RefreshTokens.Add(new RefreshToken(
            stored.UserId, newHash, stored.FamilyId, now, now.Add(_options.RefreshTokenLifetime)));
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (new RotatedRefreshToken(user, newRawToken, stored.FamilyId), "rotated");
    }

    /// <summary>
    /// Logout: revokes every still-active token in the presented token's family, i.e. the
    /// whole session. This also covers a client logging out with an older, already-rotated
    /// token, and a refresh racing the logout: the session cannot survive either way.
    /// Unknown tokens are ignored.
    /// </summary>
    public async Task RevokeAsync(string rawToken, CancellationToken cancellationToken)
    {
        var hash = Hash(rawToken);
        var familyId = await _db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .FirstOrDefaultAsync(cancellationToken);

        if (familyId is null)
            return;

        var now = _clock.UtcNow;
        await _db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private async Task RevokeFamilyAfterReuseAsync(
        RefreshToken reused, DateTime now, CancellationToken cancellationToken)
    {
        var revokedCount = await _db.RefreshTokens
            .Where(t => t.FamilyId == reused.FamilyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

        // Security event. Identifiers only: never the raw token or its hash.
        _logger.LogWarning(ReuseDetectedEvent,
            "SECURITY: refresh token reuse detected for user {UserId}, token family {FamilyId} " +
            "(token record {TokenId}). Revoked {RevokedCount} active token(s); the user must sign in again.",
            reused.UserId, reused.FamilyId, reused.Id, revokedCount);
    }
}
