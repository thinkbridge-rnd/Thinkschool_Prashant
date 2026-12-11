using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using QuotesApi.Auth;
using QuotesApi.Models;

namespace Quotes.Tests.Unit.Auth;

/// <summary>What the API puts into its own access tokens decides what the caller may do.</summary>
public sealed class JwtTokenServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
    private readonly IClock _clock = Substitute.For<IClock>();

    public JwtTokenServiceTests() => _clock.UtcNow.Returns(Now);

    [Fact]
    public async Task CreateAccessToken_IsSignedForThisApi_AndCarriesUserSessionAndWriteScope()
    {
        var options = TestConfig.Jwt();
        var sessionId = Guid.NewGuid();

        var token = new JwtTokenService(options, _clock).CreateAccessToken(new User("Ada@Example.com", "hash"), sessionId);

        var result = await Validate(token.Token, options);
        result.IsValid.Should().BeTrue();
        var jwt = (JsonWebToken)result.SecurityToken;
        jwt.GetClaim("email").Value.Should().Be("ada@example.com");
        jwt.GetClaim("sid").Value.Should().Be(sessionId.ToString());
        jwt.GetClaim("scope").Value.Should().Be("quotes.write");
        jwt.TryGetClaim("roles", out _).Should().BeFalse("a user not in Jwt:AdminEmails is not a moderator");
    }

    [Fact]
    public void CreateAccessToken_LifetimeComesFromOptions_AndStartsAtTheClock()
    {
        var options = new JwtOptions
        {
            Issuer = TestConfig.Issuer, Audience = TestConfig.Audience,
            SigningKey = TestConfig.NewSigningKey(), AccessTokenMinutes = 5
        };

        var token = new JwtTokenService(options, _clock).CreateAccessToken(new User("a@example.com", "hash"), Guid.NewGuid());

        token.ExpiresInSeconds.Should().Be(300);
        var jwt = new JsonWebToken(token.Token);
        jwt.ValidFrom.Should().Be(Now);
        jwt.ValidTo.Should().Be(Now.AddMinutes(5));
    }

    [Fact]
    public void CreateAccessToken_AdminEmail_GetsModeratorRole()
    {
        var options = TestConfig.Jwt("moderator@example.com");

        var token = new JwtTokenService(options, _clock).CreateAccessToken(new User("Moderator@Example.com", "hash"), Guid.NewGuid());

        new JsonWebToken(token.Token).GetClaim("roles").Value.Should().Be(Roles.QuotesAdmin);
    }

    [Fact]
    public async Task CreateAccessToken_SignedWithAnotherKey_DoesNotValidate()
    {
        var token = new JwtTokenService(TestConfig.Jwt(), _clock).CreateAccessToken(new User("a@example.com", "hash"), Guid.NewGuid());

        var result = await Validate(token.Token, TestConfig.Jwt()); // fresh random key

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void CreateRefreshToken_Is256RandomBits_DifferentEveryTime()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => JwtTokenService.CreateRefreshToken()).ToList();

        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().AllSatisfy(t => t.Should().HaveLength(43)); // 32 bytes as unpadded base64url
    }

    private Task<TokenValidationResult> Validate(string token, JwtOptions options) =>
        new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(options.SigningKeyBytes),
            LifetimeValidator = (_, _, _, _) => true // lifetime is checked against the fake clock above
        });
}
