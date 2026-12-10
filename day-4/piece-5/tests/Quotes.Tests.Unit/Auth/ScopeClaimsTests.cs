using System.Security.Claims;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Policies use RequireClaim("scope", "quotes.write"), which compares whole claim values. If the
/// packed "scope"/"scp" string were not split, a token with "openid quotes.write" would get 403.
/// </summary>
public sealed class ScopeClaimsTests
{
    [Fact]
    public void Expand_PackedLocalScope_OneClaimPerScope()
    {
        var identity = Identity(("scope", "openid  quotes.write "));

        ScopeClaims.Expand(identity);

        Scopes(identity).Should().BeEquivalentTo("openid", "quotes.write");
    }

    [Fact]
    public void Expand_EntraScp_BecomesScopeClaims_AndScpIsRemoved()
    {
        var identity = Identity(("scp", "quotes.write quotes.read"));

        ScopeClaims.Expand(identity);

        Scopes(identity).Should().BeEquivalentTo("quotes.write", "quotes.read");
        identity.HasClaim(c => c.Type == "scp").Should().BeFalse();
    }

    [Fact]
    public void Expand_SameScopeInScopeAndScp_IsKeptOnce()
    {
        var identity = Identity(("scope", "quotes.write"), ("scp", "quotes.write"));

        ScopeClaims.Expand(identity);

        Scopes(identity).Should().ContainSingle().Which.Should().Be("quotes.write");
    }

    [Fact]
    public void Expand_NoScopes_LeavesOtherClaimsAlone()
    {
        var identity = Identity(("sub", "7"), ("roles", "Quotes.Admin"));

        ScopeClaims.Expand(identity);

        identity.Claims.Select(c => (c.Type, c.Value)).Should().Equal(("sub", "7"), ("roles", "Quotes.Admin"));
    }

    [Fact]
    public void Expand_DoesNotSplitScopesFromOtherClaimTypes()
    {
        var identity = Identity(("scope", "quotes.write"), ("name", "Ada Lovelace"));

        ScopeClaims.Expand(identity);

        identity.FindFirst("name")!.Value.Should().Be("Ada Lovelace");
    }

    private static ClaimsIdentity Identity(params (string Type, string Value)[] claims) =>
        new(claims.Select(c => new Claim(c.Type, c.Value)), "Bearer");

    private static IEnumerable<string> Scopes(ClaimsIdentity identity) =>
        identity.FindAll(QuotesApi.Auth.Scopes.ClaimType).Select(c => c.Value);
}
