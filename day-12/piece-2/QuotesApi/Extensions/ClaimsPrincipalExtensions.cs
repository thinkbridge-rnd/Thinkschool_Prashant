using System.Security.Claims;

namespace QuotesApi.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// One stable user id regardless of token source.
    /// Entra: "oid" (the user's object id, same across apps). Local JWT: "sub" (our User.Id).
    /// Requires MapInboundClaims = false so the raw claim names are preserved.
    /// </summary>
    public static string? GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue("oid") ?? user.FindFirstValue("sub");
}
