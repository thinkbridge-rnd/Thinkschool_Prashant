using Microsoft.Extensions.Options;

namespace QuotesApi.Auth;

/// <summary>
/// Typed view of the "Entra" section. All values are public identifiers, not secrets:
/// the API only VERIFIES tokens against Entra's public signing keys, it never holds a client secret.
/// Leave TenantId/ClientId empty to run with local JWT only.
/// </summary>
public sealed record EntraOptions
{
    public const string SectionName = "Entra";
    public const string Scheme = "EntraBearer";

    public string TenantId { get; init; } = "";
    public string ClientId { get; init; } = "";
    public string Audience { get; init; } = "";
    public string RequiredScope { get; init; } = "access_as_user";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(TenantId) && !string.IsNullOrWhiteSpace(ClientId);

    // v2.0 endpoint: tokens issued with accessTokenAcceptedVersion = 2
    public string Authority => $"https://login.microsoftonline.com/{TenantId}/v2.0";

    // Entra can stamp either of these as `iss`, depending on the token version
    // configured on the app registration (v1 -> sts.windows.net, v2 -> login.microsoftonline.com).
    public IReadOnlyList<string> ValidIssuers =>
    [
        Authority,
        $"https://sts.windows.net/{TenantId}/"
    ];

    // The "audience" is whatever the token's `aud` claim holds:
    //  - v2 tokens: the client id GUID
    //  - v1 tokens: the Application ID URI (api://{clientId} by default)
    public IReadOnlyList<string> ValidAudiences
    {
        get
        {
            var audiences = new List<string> { ClientId, $"api://{ClientId}" };
            if (!string.IsNullOrWhiteSpace(Audience) && !audiences.Contains(Audience))
                audiences.Add(Audience);
            return audiences;
        }
    }
}

public sealed class EntraOptionsValidator : IValidateOptions<EntraOptions>
{
    public ValidateOptionsResult Validate(string? name, EntraOptions options)
    {
        // Half-configured Entra is almost certainly a mistake; fail loudly instead of silently disabling it.
        var hasTenant = !string.IsNullOrWhiteSpace(options.TenantId);
        var hasClient = !string.IsNullOrWhiteSpace(options.ClientId);
        if (hasTenant != hasClient)
            return ValidateOptionsResult.Fail("'Entra:TenantId' and 'Entra:ClientId' must be set together (or both left empty).");

        if (options.IsConfigured && string.IsNullOrWhiteSpace(options.RequiredScope))
            return ValidateOptionsResult.Fail("'Entra:RequiredScope' must not be empty when Entra is configured.");

        return ValidateOptionsResult.Success;
    }
}
