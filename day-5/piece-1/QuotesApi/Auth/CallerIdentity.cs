using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace QuotesApi.Auth;

// One stable owner ID per caller, whichever scheme authenticated them. The prefix keeps
// the two identity providers apart: local user 7 and an Entra user can never collide.
public sealed class CallerIdentity(JwtOptions jwt)
{
    public const string LocalPrefix = "local:";
    public const string EntraPrefix = "entra:";

    // "local:{sub}" for the API's own tokens (sub = Users.Id).
    // "entra:{oid}" for Entra tokens: oid is the user's ID in the tenant, the same in v1.0 and v2.0
    // tokens, while Entra's "sub" differs per app. Null when the caller has no user identity
    // (for example an Entra app-only token without oid).

    public string? GetOwnerId(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return null;

        var issuer = user.FindFirstValue(JwtRegisteredClaimNames.Iss);
        if (string.Equals(issuer, jwt.Issuer, StringComparison.Ordinal))
        {
            var sub = user.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return string.IsNullOrEmpty(sub) ? null : LocalPrefix + sub;
        }

        var oid = user.FindFirstValue("oid");
        return string.IsNullOrEmpty(oid) ? null : EntraPrefix + oid;
    }
}
