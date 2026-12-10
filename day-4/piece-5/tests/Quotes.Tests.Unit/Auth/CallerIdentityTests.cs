using System.Security.Claims;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// The owner ID decides who may delete a quote. Local and Entra users must never map to the same
/// ID, and a caller without a user identity must get none (so they own nothing).
/// </summary>
public sealed class CallerIdentityTests
{
    private readonly CallerIdentity _callers = new(TestConfig.Jwt());

    [Fact]
    public void GetOwnerId_LocalToken_IsLocalPrefixPlusSub()
    {
        var user = Authenticated(("iss", TestConfig.Issuer), ("sub", "7"));

        _callers.GetOwnerId(user).Should().Be("local:7");
    }

    [Fact]
    public void GetOwnerId_EntraToken_IsEntraPrefixPlusOid_NotSub()
    {
        var user = Authenticated(("iss", "https://login.microsoftonline.com/t/v2.0"), ("sub", "7"), ("oid", "abc-123"));

        _callers.GetOwnerId(user).Should().Be("entra:abc-123");
    }

    [Fact]
    public void GetOwnerId_EntraTokenWithOidEqualToALocalSub_DoesNotCollide()
    {
        var local = Authenticated(("iss", TestConfig.Issuer), ("sub", "7"));
        var entra = Authenticated(("iss", "https://login.microsoftonline.com/t/v2.0"), ("oid", "7"));

        _callers.GetOwnerId(local).Should().NotBe(_callers.GetOwnerId(entra));
    }

    [Fact]
    public void GetOwnerId_LocalTokenWithoutSub_IsNull()
    {
        _callers.GetOwnerId(Authenticated(("iss", TestConfig.Issuer))).Should().BeNull();
    }

    [Fact]
    public void GetOwnerId_EntraAppOnlyTokenWithoutOid_IsNull()
    {
        _callers.GetOwnerId(Authenticated(("iss", "https://login.microsoftonline.com/t/v2.0"))).Should().BeNull();
    }

    [Fact]
    public void GetOwnerId_NotAuthenticated_IsNull_EvenWithClaims()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("iss", TestConfig.Issuer), new Claim("sub", "7")]));

        _callers.GetOwnerId(anonymous).Should().BeNull();
    }

    private static ClaimsPrincipal Authenticated(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), authenticationType: "Bearer"));
}
