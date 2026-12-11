namespace QuotesApi.Domain;

/// <summary>What presenting a refresh token at a given moment means.</summary>
public enum RefreshTokenStatus
{
    /// <summary>Unrevoked and unexpired: may be rotated.</summary>
    Usable,
    /// <summary>Already rotated and presented again: the token leaked; revoke its whole family.</summary>
    Reused,
    /// <summary>Revoked without rotation (logout, or its family was revoked).</summary>
    Revoked,
    /// <summary>Past its expiry.</summary>
    Expired
}

public sealed class RefreshToken
{
    public const int HashLength = 64; // SHA-256 as lowercase hex

    // Used by EF Core to materialize rows.
    private RefreshToken() { }

    public RefreshToken(int userId, string tokenHash, Guid familyId, DateTime createdAt, DateTime expiresAt)
    {
        UserId = userId;
        TokenHash = tokenHash;
        FamilyId = familyId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public int Id { get; private set; }

    public int UserId { get; private init; }

    public string TokenHash { get; private init; } = string.Empty;

    public Guid FamilyId { get; private init; }

    public DateTime CreatedAt { get; private init; }

    public DateTime ExpiresAt { get; private init; }

    public DateTime? RevokedAt { get; private set; }

    /// <summary>Hash of the token that replaced this one during rotation; null if never rotated.</summary>
    public string? ReplacedByTokenHash { get; private set; }

    public bool WasReplaced => ReplacedByTokenHash is not null;

    public bool IsExpired(DateTime now) => now >= ExpiresAt;

    /// <summary>
    /// The reuse-detection rule. Reuse is checked first: a rotated token presented again means it
    /// leaked, even if it has since expired or its family was already revoked.
    /// </summary>
    public RefreshTokenStatus CheckUsable(DateTime now) =>
        WasReplaced ? RefreshTokenStatus.Reused
        : RevokedAt is not null ? RefreshTokenStatus.Revoked
        : IsExpired(now) ? RefreshTokenStatus.Expired
        : RefreshTokenStatus.Usable;

    // Revocation and rotation are not methods here on purpose: RefreshTokenService does them with
    // conditional SQL UPDATEs (ExecuteUpdateAsync), which is what makes concurrent rotation safe.
}
