using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// The API must refuse to start with a weak or missing JWT setup rather than issue tokens anyone
/// could forge. Each test removes or breaks one setting.
/// </summary>
public sealed class JwtOptionsTests
{
    [Fact]
    public void LoadAndValidate_ValidSection_ReturnsOptionsWithDefaults()
    {
        var options = JwtOptions.LoadAndValidate(TestConfig.Build());

        options.Issuer.Should().Be(TestConfig.Issuer);
        options.Audience.Should().Be(TestConfig.Audience);
        options.SigningKeyBytes.Should().HaveCount(32);
        options.AccessTokenMinutes.Should().Be(15);
        options.RefreshTokenDays.Should().Be(7);
    }

    [Theory]
    [InlineData("Jwt:Issuer", "Jwt:Issuer is required")]
    [InlineData("Jwt:Audience", "Jwt:Audience is required")]
    [InlineData("Jwt:SigningKey", "Jwt:SigningKey is missing")]
    public void LoadAndValidate_RequiredSettingMissing_Throws(string key, string expectedMessage)
    {
        var act = () => JwtOptions.LoadAndValidate(TestConfig.Build((key, "  ")));

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{expectedMessage}*");
    }

    [Fact]
    public void LoadAndValidate_NoJwtSectionAtAll_Throws()
    {
        var empty = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();

        var act = () => JwtOptions.LoadAndValidate(empty);

        act.Should().Throw<InvalidOperationException>().WithMessage("*Jwt:Issuer is required*");
    }

    [Fact]
    public void LoadAndValidate_SigningKeyNotBase64_Throws()
    {
        var act = () => JwtOptions.LoadAndValidate(TestConfig.Build(("Jwt:SigningKey", "not base64 at all!")));

        act.Should().Throw<InvalidOperationException>().WithMessage("*must be a Base64-encoded string*");
    }

    [Fact]
    public void LoadAndValidate_SigningKeyShorterThan256Bits_Throws()
    {
        var act = () => JwtOptions.LoadAndValidate(TestConfig.Build(("Jwt:SigningKey", TestConfig.NewSigningKey(31))));

        act.Should().Throw<InvalidOperationException>().WithMessage("*at least 32 bytes*it is 31 bytes*");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1441")]
    public void LoadAndValidate_AccessTokenMinutesOutOfRange_Throws(string minutes)
    {
        var act = () => JwtOptions.LoadAndValidate(TestConfig.Build(("Jwt:AccessTokenMinutes", minutes)));

        act.Should().Throw<InvalidOperationException>().WithMessage("*AccessTokenMinutes must be between 1 and 1440*");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("91")]
    public void LoadAndValidate_RefreshTokenDaysOutOfRange_Throws(string days)
    {
        var act = () => JwtOptions.LoadAndValidate(TestConfig.Build(("Jwt:RefreshTokenDays", days)));

        act.Should().Throw<InvalidOperationException>().WithMessage("*RefreshTokenDays must be between 1 and 90*");
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("1440", "90")]
    public void LoadAndValidate_LifetimesAtTheLimits_AreAccepted(string minutes, string days)
    {
        var options = JwtOptions.LoadAndValidate(TestConfig.Build(
            ("Jwt:AccessTokenMinutes", minutes), ("Jwt:RefreshTokenDays", days)));

        options.AccessTokenMinutes.Should().Be(int.Parse(minutes));
        options.RefreshTokenDays.Should().Be(int.Parse(days));
    }

    [Theory]
    [InlineData("admin@example.com", true)]
    [InlineData("  ADMIN@Example.com ", true)]
    [InlineData("user@example.com", false)]
    [InlineData("admin@example.com.evil.test", false)]
    public void IsAdmin_ComparesWholeEmailIgnoringCaseAndSpaces(string email, bool expected)
    {
        var options = TestConfig.Jwt(" Admin@Example.com ");

        options.IsAdmin(email).Should().Be(expected);
    }

    [Fact]
    public void IsAdmin_NoAdminsConfigured_IsFalseForEveryone()
    {
        TestConfig.Jwt().IsAdmin("admin@example.com").Should().BeFalse();
    }
}
