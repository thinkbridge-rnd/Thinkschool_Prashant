using QuotesApi.Models;
namespace QuotesApi.Auth;

/// <summary>
/// Settings from the "Jwt" configuration section. Issuer, Audience and lifetime
/// live in appsettings.json; SigningKey must come from User Secrets (development)
/// or an environment variable / secret store (production). It is never committed.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    private const int MinimumKeyBytes = 32; // 256 bits, the minimum for HS256

    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;

    /// <summary>Base64-encoded random key of at least 32 bytes.</summary>
    public string SigningKey { get; init; } = string.Empty;

    public int AccessTokenMinutes { get; init; } = 15;

    public int RefreshTokenDays { get; init; } = 7;

    /// <summary>
    /// Local users whose tokens carry the Quotes.Admin role (moderators). Configuration, not data
    /// in the Users table, so granting it needs access to the server's settings.
    /// </summary>
    public string[] AdminEmails { get; init; } = [];

    public bool IsAdmin(string email) =>
        AdminEmails.Any(admin => string.Equals(admin.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase));

    public byte[] SigningKeyBytes => Convert.FromBase64String(SigningKey);

    /// <summary>Reads the section and fails fast with a clear message if anything is missing or weak.</summary>
    public static JwtOptions LoadAndValidate(IConfiguration configuration)
    {
        var options = configuration.GetSection(SectionName).Get<JwtOptions>() ?? new JwtOptions();

        if (string.IsNullOrWhiteSpace(options.Issuer))
            throw Invalid("Jwt:Issuer is required.");
        if (string.IsNullOrWhiteSpace(options.Audience))
            throw Invalid("Jwt:Audience is required.");
        if (string.IsNullOrWhiteSpace(options.SigningKey))
            throw Invalid("Jwt:SigningKey is missing. For local development run: " +
                "dotnet user-secrets set \"Jwt:SigningKey\" \"<base64 of 32 random bytes>\"");

        var keyBytes = new byte[options.SigningKey.Length];
        if (!Convert.TryFromBase64String(options.SigningKey, keyBytes, out var keyLength))
            throw Invalid("Jwt:SigningKey must be a Base64-encoded string.");
        if (keyLength < MinimumKeyBytes)
            throw Invalid($"Jwt:SigningKey must be at least {MinimumKeyBytes} bytes (256 bits) " +
                $"after Base64 decoding; it is {keyLength} bytes.");

        if (options.AccessTokenMinutes is < 1 or > 1440)
            throw Invalid("Jwt:AccessTokenMinutes must be between 1 and 1440.");

        if (options.RefreshTokenDays is < 1 or > 90)
            throw Invalid("Jwt:RefreshTokenDays must be between 1 and 90.");

        return options;
    }

    private static InvalidOperationException Invalid(string message) =>
        new($"Invalid JWT configuration: {message}");
}
