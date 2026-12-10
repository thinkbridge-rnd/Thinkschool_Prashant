using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Entra ID is optional, but once configured it must be a single, specific tenant: a typo or
/// "common" would make the API trust tokens from any Microsoft tenant.
/// </summary>
public sealed class EntraIdOptionsTests
{
    [Fact]
    public void LoadAndValidate_NotConfigured_ReturnsNull()
    {
        EntraIdOptions.LoadAndValidate(TestConfig.Build()).Should().BeNull();
    }

    [Fact]
    public void LoadAndValidate_BlankIds_ReturnsNull()
    {
        var config = TestConfig.Build(("EntraId:TenantId", " "), ("EntraId:ClientId", ""));

        EntraIdOptions.LoadAndValidate(config).Should().BeNull();
    }

    [Theory]
    [InlineData("common")]
    [InlineData("organizations")]
    [InlineData("contoso.onmicrosoft.com")]
    [InlineData("")] // ClientId set, TenantId forgotten
    public void LoadAndValidate_TenantIdNotAGuid_Throws(string tenantId)
    {
        var act = () => EntraIdOptions.LoadAndValidate(TestConfig.WithEntra(("EntraId:TenantId", tenantId)));

        act.Should().Throw<InvalidOperationException>().WithMessage("*EntraId:TenantId must be the Directory (tenant) ID GUID*");
    }

    [Fact]
    public void LoadAndValidate_ClientIdNotAGuid_Throws()
    {
        var act = () => EntraIdOptions.LoadAndValidate(TestConfig.WithEntra(("EntraId:ClientId", "api://quotes")));

        act.Should().Throw<InvalidOperationException>().WithMessage("*EntraId:ClientId must be the Application (client) ID GUID*");
    }

    [Theory]
    [InlineData("http://login.microsoftonline.com/")]
    [InlineData("login.microsoftonline.com")]
    public void LoadAndValidate_InstanceNotAbsoluteHttps_Throws(string instance)
    {
        var act = () => EntraIdOptions.LoadAndValidate(TestConfig.WithEntra(("EntraId:Instance", instance)));

        act.Should().Throw<InvalidOperationException>().WithMessage("*EntraId:Instance must be an absolute https URL*");
    }

    [Fact]
    public void Configured_TrustsOnlyThisTenantsV1AndV2Issuers()
    {
        var entra = TestConfig.Entra();

        entra.Authority.Should().Be($"https://login.microsoftonline.com/{TestConfig.TenantId}/v2.0");
        entra.ValidIssuers.Should().Equal(
            $"https://login.microsoftonline.com/{TestConfig.TenantId}/v2.0",
            $"https://sts.windows.net/{TestConfig.TenantId}/");
    }

    [Fact]
    public void ValidAudiences_NoAudienceConfigured_AreClientIdAndDefaultAppIdUri()
    {
        TestConfig.Entra().ValidAudiences.Should().Equal(TestConfig.ClientId, $"api://{TestConfig.ClientId}");
    }

    [Fact]
    public void ValidAudiences_CustomAudience_ReplacesTheDefaultAppIdUri()
    {
        var entra = EntraIdOptions.LoadAndValidate(TestConfig.WithEntra(("EntraId:Audience", "api://quotes.example.com")))!;

        entra.ValidAudiences.Should().Equal(TestConfig.ClientId, "api://quotes.example.com");
    }

    [Fact]
    public void ValidAudiences_AudienceEqualToClientId_IsListedOnce()
    {
        var entra = EntraIdOptions.LoadAndValidate(TestConfig.WithEntra(("EntraId:Audience", TestConfig.ClientId.ToUpperInvariant())))!;

        entra.ValidAudiences.Should().ContainSingle();
    }
}
