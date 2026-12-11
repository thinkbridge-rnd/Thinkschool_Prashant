namespace QuotesApi.Auth;

/// <summary>
/// The "SeedUser" section: a local test account created at startup in Development only.
/// Both values come from user secrets (the password is a secret; ConfigurationSecretsGuard refuses it
/// in appsettings*.json):
/// <code>
/// dotnet user-secrets set "SeedUser:Email" "dev@quotes.local"
/// dotnet user-secrets set "SeedUser:Password" "..."
/// </code>
/// </summary>
public sealed record SeedUserOptions
{
    public const string SectionName = "SeedUser";

    public string Email { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;

    /// <summary>Nothing is seeded unless both are set.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrEmpty(Password);
}
