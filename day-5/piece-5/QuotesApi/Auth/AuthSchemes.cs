using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Auth;

/// <summary>The API's authentication schemes and the rule that picks one per request.</summary>
public static class AuthSchemes
{
    /// <summary>Default scheme. It authenticates nothing itself: it forwards to one of the two below.</summary>
    public const string Selector = "LocalOrEntra";

    /// <summary>The API's own HS256 tokens from POST /api/auth/login, for internal callers.</summary>
    public const string LocalJwt = "LocalJwt";

    /// <summary>Access tokens issued by Microsoft Entra ID, for SPA users.</summary>
    public const string EntraId = "EntraId";

    private const string BearerPrefix = "Bearer ";
    private static readonly JsonWebTokenHandler Handler = new();

    /// <summary>
    /// Picks the scheme from the bearer token's "iss" claim. The token is only read here,
    /// not trusted: the chosen scheme still validates signature, issuer, audience and
    /// lifetime, so a forged "iss" only selects which validator rejects the token.
    /// Anything that is not an Entra token for this tenant (no header, a malformed token,
    /// an unknown issuer) goes to LocalJwt, which answers 401 with a Bearer challenge.
    /// </summary>
    public static string SelectScheme(HttpContext context, EntraIdOptions? entra)
    {
        if (entra is null)
            return LocalJwt;

        var issuer = ReadIssuer(context.Request.Headers.Authorization.ToString());
        return issuer is not null && entra.ValidIssuers.Contains(issuer, StringComparer.Ordinal)
            ? EntraId
            : LocalJwt;
    }

    private static string? ReadIssuer(string authorization)
    {
        if (!authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var token = authorization[BearerPrefix.Length..].Trim();
        if (!Handler.CanReadToken(token))
            return null;

        try
        {
            return Handler.ReadJsonWebToken(token).Issuer;
        }
        catch (Exception ex) when (ex is ArgumentException or SecurityTokenException)
        {
            return null; // malformed: let LocalJwt reject it
        }
    }
}
