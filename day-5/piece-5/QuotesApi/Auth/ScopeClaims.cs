using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace QuotesApi.Auth;

/// <summary>
/// OAuth puts all scopes in one space-separated string: "scope" in the API's own tokens,
/// "scp" in Entra tokens. RequireClaim compares whole values, so after a token is validated
/// this splits them into one "scope" claim per value. A policy can then say
/// RequireClaim("scope", "quotes.write") for both kinds of token.
/// </summary>
public static class ScopeClaims
{
    private const string EntraScopeClaimType = "scp";

    public static Task ExpandAsync(TokenValidatedContext context)
    {
        if (context.Principal?.Identity is ClaimsIdentity identity)
            Expand(identity);
        return Task.CompletedTask;
    }

    public static void Expand(ClaimsIdentity identity)
    {
        var packed = identity.FindAll(c => c.Type is Scopes.ClaimType or EntraScopeClaimType).ToList();
        if (packed.Count == 0)
            return;

        var values = packed
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var claim in packed)
            identity.RemoveClaim(claim);
        foreach (var value in values)
            identity.AddClaim(new Claim(Scopes.ClaimType, value));
    }
}
