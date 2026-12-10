namespace QuotesApi.Auth;
public sealed class EntraIdOptions
{
    public const string SectionName = "EntraId";

    // Sign-in host. Change only for sovereign clouds.<
    public string Instance { get; init; } = "https://login.microsoftonline.com/";

    /// Directory (tenant) ID of the app registration.
    public string TenantId { get; init; } = string.Empty;

    // Application (client) ID of the API's app registration.
    public string ClientId { get; init; } = string.Empty;

   
    // Application ID URI from "Expose an API". Optional; defaults to api://{ClientId}.
   
    public string Audience { get; init; } = string.Empty;

    /// True when an app registration is configured and Entra tokens are accepted.
    public bool Enabled => !string.IsNullOrWhiteSpace(TenantId) || !string.IsNullOrWhiteSpace(ClientId);

    /// https://login.microsoftonline.com/{tenant}/v2.0: where signing keys are discovered.
    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId}/v2.0";
     
    public IReadOnlyList<string> ValidIssuers =>
    [
        Authority,
        $"https://sts.windows.net/{TenantId}/"
    ];

    /// The "aud" values accepted: v2.0 tokens carry the client ID, v1.0 tokens carry the
    /// Application ID URI.
    public IReadOnlyList<string> ValidAudiences =>
        new[] { ClientId, string.IsNullOrWhiteSpace(Audience) ? $"api://{ClientId}" : Audience }
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
            
    /// Reads the section. Returns null when Entra is not configured, and fails fast with a
    /// clear message when it is only partly or wrongly configured.
    public static EntraIdOptions? LoadAndValidate(IConfiguration configuration)
    {
        var options = configuration.GetSection(SectionName).Get<EntraIdOptions>() ?? new EntraIdOptions();
        if (!options.Enabled)
            return null;

        // A single-tenant API: "common" or "organizations" would accept tokens from any tenant.
        if (!Guid.TryParse(options.TenantId, out _))
            throw Invalid("EntraId:TenantId must be the Directory (tenant) ID GUID of your tenant.");
        if (!Guid.TryParse(options.ClientId, out _))
            throw Invalid("EntraId:ClientId must be the Application (client) ID GUID of the API's app registration.");
        if (!Uri.TryCreate(options.Instance, UriKind.Absolute, out var instance) || instance.Scheme != Uri.UriSchemeHttps)
            throw Invalid("EntraId:Instance must be an absolute https URL.");

        return options;
    }

    private static InvalidOperationException Invalid(string message) =>
        new($"Invalid Entra ID configuration: {message}");
}
