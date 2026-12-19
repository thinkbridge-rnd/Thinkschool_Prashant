namespace QuotesApi.Models;

public sealed class RefreshToken
{
    public string TokenHash { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public Guid FamilyId { get; set; }
}
