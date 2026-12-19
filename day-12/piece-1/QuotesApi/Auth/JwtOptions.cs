using Microsoft.Extensions.Options;

namespace QuotesApi.Auth;

/// <summary>
/// Typed view of the "Jwt" configuration section. Non-secret values live in appsettings.json;
/// <see cref="SigningKey"/> is a SECRET and must come from user-secrets (dev) or an environment
/// variable / Key Vault (prod): Jwt__SigningKey.
/// </summary>
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = "";
    public string Audience { get; init; } = "";

    /// <summary>Base64-encoded 256-bit key. Never put this in appsettings.json.</summary>
    public string SigningKey { get; init; } = "";

    /// <summary>Bound from a TimeSpan string such as "00:15:00" (env var: Jwt__AccessTokenLifetime).</summary>
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>The decoded key bytes. Safe to call only after validation has passed.</summary>
    public byte[] GetSigningKeyBytes() => Convert.FromBase64String(SigningKey);
}

/// <summary>Runs at startup (ValidateOnStart), so a bad or missing value stops the app immediately.</summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
            errors.Add("'Jwt:Issuer' is required.");
        if (string.IsNullOrWhiteSpace(options.Audience))
            errors.Add("'Jwt:Audience' is required.");

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            errors.Add("'Jwt:SigningKey' is required. Set it with `dotnet user-secrets set Jwt:SigningKey <base64>` " +
                       "or the Jwt__SigningKey environment variable.");
        }
        else
        {
            try
            {
                if (options.GetSigningKeyBytes().Length != 32)
                    errors.Add("'Jwt:SigningKey' must decode to exactly 32 bytes (256 bits).");
            }
            catch (FormatException)
            {
                errors.Add("'Jwt:SigningKey' must be a Base64-encoded 256-bit key.");
            }
        }

        if (options.AccessTokenLifetime <= TimeSpan.Zero)
            errors.Add("'Jwt:AccessTokenLifetime' must be greater than zero.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
