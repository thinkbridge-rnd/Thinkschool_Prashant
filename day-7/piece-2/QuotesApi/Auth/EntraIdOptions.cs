using Microsoft.Extensions.Options;

namespace QuotesApi.Auth;

/// <summary>
/// The "EntraId" configuration section, bound with the options pattern (see AuthenticationExtensions).
/// Optional: when TenantId and ClientId are both empty, Entra ID tokens are simply not accepted.
/// Nothing here is a secret (IDs and URLs), but tenant-specific values go in user secrets or
/// environment variables rather than the committed appsettings.json.
/// </summary>
public sealed record EntraIdOptions
{
    public const string SectionName = "EntraId";

    /// <summary>Sign-in host. Change only for sovereign clouds.</summary>
    public string Instance { get; init; } = "https://login.microsoftonline.com/";

    /// <summary>Directory (tenant) ID of the app registration.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>Application (client) ID of the API's app registration.</summary>
    public string ClientId { get; init; } = string.Empty;

    /// <summary>Application ID URI from "Expose an API". Optional; defaults to api://{ClientId}.</summary>
    public string Audience { get; init; } = string.Empty;

    /// <summary>True when an app registration is configured and Entra tokens are accepted.</summary>
    public bool Enabled => !string.IsNullOrWhiteSpace(TenantId) || !string.IsNullOrWhiteSpace(ClientId);

    /// <summary>https://login.microsoftonline.com/{tenant}/v2.0: where signing keys are discovered.</summary>
    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId}/v2.0";

    public IReadOnlyList<string> ValidIssuers =>
    [
        Authority,
        $"https://sts.windows.net/{TenantId}/"
    ];

    /// <summary>
    /// The "aud" values accepted: v2.0 tokens carry the client ID, v1.0 tokens carry the
    /// Application ID URI.
    /// </summary>
    public IReadOnlyList<string> ValidAudiences =>
        new[] { ClientId, string.IsNullOrWhiteSpace(Audience) ? $"api://{ClientId}" : Audience }
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}

/// <summary>Not configured is valid (Entra is off); partly or wrongly configured fails at startup.</summary>
public sealed class EntraIdOptionsValidator : IValidateOptions<EntraIdOptions>
{
    public ValidateOptionsResult Validate(string? name, EntraIdOptions options)
    {
        if (!options.Enabled)
            return ValidateOptionsResult.Success;

        var errors = new List<string>();

        // A single-tenant API: "common" or "organizations" would accept tokens from any tenant.
        if (!Guid.TryParse(options.TenantId, out _))
            errors.Add("EntraId:TenantId must be the Directory (tenant) ID GUID of your tenant.");
        if (!Guid.TryParse(options.ClientId, out _))
            errors.Add("EntraId:ClientId must be the Application (client) ID GUID of the API's app registration.");
        if (!Uri.TryCreate(options.Instance, UriKind.Absolute, out var instance) || instance.Scheme != Uri.UriSchemeHttps)
            errors.Add("EntraId:Instance must be an absolute https URL.");

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors.Select(e => "Invalid Entra ID configuration: " + e));
    }
}
