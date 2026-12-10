using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// The selector reads the token's "iss" (without trusting it) to choose which validator runs.
/// Only a token claiming to come from this Entra tenant may go to the Entra validator; everything
/// else, including garbage, must go to LocalJwt, which rejects it with 401.
/// </summary>
public sealed class AuthSchemesTests
{
    private readonly EntraIdOptions _entra = TestConfig.Entra();

    [Fact]
    public void SelectScheme_EntraNotConfigured_AlwaysLocalJwt()
    {
        var context = WithAuthorization("Bearer " + UnsignedToken(_entra.Authority));

        AuthSchemes.SelectScheme(context, entra: null).Should().Be(AuthSchemes.LocalJwt);
    }

    [Fact]
    public void SelectScheme_TokenFromThisTenantV2Issuer_EntraId()
    {
        var context = WithAuthorization("Bearer " + UnsignedToken(_entra.ValidIssuers[0]));

        AuthSchemes.SelectScheme(context, _entra).Should().Be(AuthSchemes.EntraId);
    }

    [Fact]
    public void SelectScheme_TokenFromThisTenantV1Issuer_LowercaseBearer_EntraId()
    {
        var context = WithAuthorization("bearer " + UnsignedToken(_entra.ValidIssuers[1]));

        AuthSchemes.SelectScheme(context, _entra).Should().Be(AuthSchemes.EntraId);
    }

    [Theory]
    [InlineData("quotes-api")]                                                            // our own local token
    [InlineData("https://login.microsoftonline.com/99999999-9999-9999-9999-999999999999/v2.0")] // another tenant
    public void SelectScheme_TokenFromAnyOtherIssuer_LocalJwt(string issuer)
    {
        var context = WithAuthorization("Bearer " + UnsignedToken(issuer));

        AuthSchemes.SelectScheme(context, _entra).Should().Be(AuthSchemes.LocalJwt);
    }

    [Theory]
    [InlineData("")]                        // no Authorization header
    [InlineData("Basic dXNlcjpwYXNz")]      // not a bearer token
    [InlineData("Bearer not-a-jwt")]        // malformed
    [InlineData("Bearer a.b.c")]            // three parts, but not base64url JSON
    public void SelectScheme_NoReadableBearerToken_LocalJwt(string authorization)
    {
        AuthSchemes.SelectScheme(WithAuthorization(authorization), _entra).Should().Be(AuthSchemes.LocalJwt);
    }

    private static HttpContext WithAuthorization(string authorization)
    {
        var context = new DefaultHttpContext();
        if (authorization.Length > 0)
            context.Request.Headers.Authorization = authorization;
        return context;
    }

    /// <summary>The selector never checks signatures, so an unsigned token is enough here.</summary>
    private static string UnsignedToken(string issuer) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = "api",
            Expires = DateTime.UtcNow.AddMinutes(5)
        });
}
