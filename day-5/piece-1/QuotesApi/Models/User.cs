namespace QuotesApi.Models;

public sealed class User
{
    public const int EmailMaxLength = 256;

    // Used by EF Core to materialize rows.
    private User() { }

    /// <param name="email">Login email; stored normalized (trimmed, lower-case).</param>
    /// <param name="passwordHash">A BCrypt hash, never the plain-text password.</param>
    public User(string email, string passwordHash)
    {
        Email = NormalizeEmail(email);
        PasswordHash = passwordHash;
    }

    public int Id { get; private set; }

    public string Email { get; private init; } = string.Empty;

    public string PasswordHash { get; private init; } = string.Empty;

    /// <summary>Emails are compared case-insensitively, so they are stored and looked up normalized.</summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
