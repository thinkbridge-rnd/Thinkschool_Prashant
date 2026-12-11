using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Pins the token-validation settings that make the API secure. Each assertion is a line that,
/// if someone "simplified" it away, would let forged, expired or foreign tokens in. The Entra
/// scheme cannot be exercised over HTTP in tests (it needs real Microsoft-signed tokens), so this
/// is where its settings are checked.
/// </summary>
public sealed class AuthenticationRegistrationTests
{
    [Fact]
    public async Task LocalOnly_RegistersSelectorAndLocalJwt_ButNoEntraScheme()
    {
        var provider = Build(TestConfig.Build());

        var schemes = (await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync())
            .Select(s => s.Name);

        schemes.Should().BeEquivalentTo(AuthSchemes.Selector, AuthSchemes.LocalJwt);
        (await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetDefaultAuthenticateSchemeAsync())!
            .Name.Should().Be(AuthSchemes.Selector);
    }

    [Fact]
    public void LocalJwt_AcceptsOnlyOurIssuerAudienceKeyAndHs256_WithNoClockSkew()
    {
        var config = TestConfig.Build();
        var jwt = JwtOptions.LoadAndValidate(config);

        var p = JwtBearer(Build(config), AuthSchemes.LocalJwt).TokenValidationParameters;

        p.ValidateIssuer.Should().BeTrue();
        p.ValidIssuer.Should().Be(TestConfig.Issuer);
        p.ValidateAudience.Should().BeTrue();
        p.ValidAudience.Should().Be(TestConfig.Audience);
        p.ValidateIssuerSigningKey.Should().BeTrue();
        p.IssuerSigningKey.Should().BeOfType<SymmetricSecurityKey>()
            .Which.Key.Should().Equal(jwt.SigningKeyBytes);
        p.ValidAlgorithms.Should().Equal(SecurityAlgorithms.HmacSha256);
        p.ValidateLifetime.Should().BeTrue();
        p.RequireExpirationTime.Should().BeTrue();
        p.ClockSkew.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void LocalJwt_KeepsShortClaimNames_AndChecksTheSessionOnEveryRequest()
    {
        var options = JwtBearer(Build(TestConfig.Build()), AuthSchemes.LocalJwt);

        options.MapInboundClaims.Should().BeFalse();
        options.Events.OnTokenValidated.Should().NotBeNull();
    }

    [Fact]
    public void EntraConfigured_AcceptsOnlyThisTenantAndAudience_AndRs256()
    {
        var options = JwtBearer(Build(TestConfig.WithEntra()), AuthSchemes.EntraId);
        var p = options.TokenValidationParameters;

        options.Authority.Should().Be($"https://login.microsoftonline.com/{TestConfig.TenantId}/v2.0");
        options.MapInboundClaims.Should().BeFalse();
        p.ValidateIssuer.Should().BeTrue();
        p.ValidIssuers.Should().BeEquivalentTo(
            $"https://login.microsoftonline.com/{TestConfig.TenantId}/v2.0",
            $"https://sts.windows.net/{TestConfig.TenantId}/");
        p.ValidateAudience.Should().BeTrue();
        p.ValidAudiences.Should().BeEquivalentTo(TestConfig.ClientId, $"api://{TestConfig.ClientId}");
        p.ValidateIssuerSigningKey.Should().BeTrue();
        p.ValidAlgorithms.Should().Equal(SecurityAlgorithms.RsaSha256);
        p.ValidateLifetime.Should().BeTrue();
        p.RequireExpirationTime.Should().BeTrue();
        p.RoleClaimType.Should().Be("roles");
    }

    [Fact]
    public void EntraConfigured_SelectorSendsThisTenantsTokensToEntra_AndOthersToLocal()
    {
        var provider = Build(TestConfig.WithEntra());
        var selector = provider.GetRequiredService<IOptionsMonitor<PolicySchemeOptions>>()
            .Get(AuthSchemes.Selector).ForwardDefaultSelector!;

        selector(WithBearer($"https://sts.windows.net/{TestConfig.TenantId}/")).Should().Be(AuthSchemes.EntraId);
        selector(WithBearer(TestConfig.Issuer)).Should().Be(AuthSchemes.LocalJwt);
    }

    [Fact]
    public void InvalidJwtConfiguration_FailsAtRegistration_NotOnFirstRequest()
    {
        var act = () => Build(TestConfig.Build(("Jwt:SigningKey", null)));

        act.Should().Throw<InvalidOperationException>().WithMessage("*Jwt:SigningKey is missing*");
    }

    private static ServiceProvider Build(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiAuthentication(configuration);
        return services.BuildServiceProvider();
    }

    private static JwtBearerOptions JwtBearer(IServiceProvider provider, string scheme) =>
        provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(scheme);

    private static HttpContext WithBearer(string issuer)
    {
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer, Audience = "api", Expires = DateTime.UtcNow.AddMinutes(5)
        });
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer " + token;
        return context;
    }
}
