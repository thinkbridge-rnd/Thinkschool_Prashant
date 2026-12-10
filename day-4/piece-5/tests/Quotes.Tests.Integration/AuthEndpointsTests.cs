using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration;

/// <summary>/api/auth: login, refresh, logout, me. Time-dependent cases move the FakeClock.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AuthEndpointsTests(SqlServerFixture sqlServer)
{
    // ----- POST /api/auth/login -----

    [Fact]
    public async Task Login_ValidCredentials_Returns200WithTokenPair()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        await api.SeedUserAsync();
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(QuotesApiFactory.UserEmail, QuotesApiFactory.Password));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await response.Content.ReadFromJsonAsync<LoginResponse>();
        tokens!.AccessToken.Should().NotBeNullOrEmpty();
        tokens.RefreshToken.Should().NotBeNullOrEmpty();
        tokens.ExpiresIn.Should().Be(15 * 60);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401ProblemDetails()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        await api.SeedUserAsync();
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(QuotesApiFactory.UserEmail, "wrong-password"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem!.Title.Should().Be("Invalid email or password.");
    }

    [Fact]
    public async Task Login_MissingFields_Returns400ProblemDetails()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("", ""));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Errors.Should().ContainKey("credentials");
    }

    // ----- POST /api/auth/refresh -----

    [Fact]
    public async Task Refresh_ValidToken_Returns200WithNewPair()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = await response.Content.ReadFromJsonAsync<LoginResponse>();
        rotated!.RefreshToken.Should().NotBe(login.RefreshToken);
    }

    [Fact]
    public async Task Refresh_EightDaysLaterOnFakeClock_Returns401BecauseTokenExpired()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();
        api.Clock.Advance(TimeSpan.FromDays(8)); // refresh tokens live 7 days

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_ReusedToken_Returns401AndRevokesTheNewestTokenToo()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();
        var rotated = await (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken)))
            .Content.ReadFromJsonAsync<LoginResponse>();

        // Act: the already-rotated token is presented again
        var reuse = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken));

        // Assert
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var newest = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(rotated!.RefreshToken));
        newest.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_UnknownToken_Returns401()
    {
        // Arrange: a well-formed token that the API never issued
        await using var api = new QuotesApiFactory(sqlServer);
        await api.LoginAsync();
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest(JwtTokenService.CreateRefreshToken()));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_EmptyToken_Returns400ProblemDetails()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(""));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Errors.Should().ContainKey("refresh_token");
    }

    // ----- POST /api/auth/logout -----

    [Fact]
    public async Task Logout_ValidToken_Returns204AndRefreshThenFails()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/logout", new RefreshTokenRequest(login.RefreshToken));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken));
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_UnknownToken_Returns204AndOtherSessionsKeepWorking()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();

        // Act: 204 either way, so the response cannot be used to probe which tokens exist
        var response = await client.PostAsJsonAsync("/api/auth/logout",
            new RefreshTokenRequest(JwtTokenService.CreateRefreshToken()));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken));
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Logout_AccessTokenOfThatSession_StopsWorkingBeforeItExpires()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);
        (await client.GetAsync("/api/auth/me")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        await client.PostAsJsonAsync("/api/auth/logout", new RefreshTokenRequest(login.RefreshToken));

        // Assert: the 15-minute access token has not expired, but its session is gone
        var response = await client.GetAsync("/api/auth/me");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ----- GET /api/auth/me -----

    [Fact]
    public async Task Me_WithToken_Returns200WithCaller()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var response = await client.GetAsync("/api/auth/me");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var me = await response.Content.ReadFromJsonAsync<MeResponse>();
        me!.Email.Should().Be(QuotesApiFactory.UserEmail);
        me.Scopes.Should().Contain("quotes.write");
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.GetAsync("/api/auth/me");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_AccessTokenIssuedTwoHoursAgo_Returns401InvalidToken()
    {
        // Arrange: wind the fake clock back so the API mints a token that has already expired
        await using var api = new QuotesApiFactory(sqlServer);
        api.Clock.Advance(TimeSpan.FromHours(-2));
        var login = await api.LoginAsync(); // 15-minute token, issued "2 hours ago"
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var response = await client.GetAsync("/api/auth/me");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle()
            .Which.Parameter.Should().Contain("error=\"invalid_token\"");
    }

    [Fact]
    public async Task Me_ValidlySignedLocalTokenWithoutSessionId_Returns401()
    {
        // Arrange: correct issuer, audience, key and lifetime, but no "sid". Such a token could
        // never be revoked by logout, so the API must not accept it.
        await using var api = new QuotesApiFactory(sqlServer);
        await api.SeedUserAsync();
        var jwt = api.Services.GetRequiredService<JwtOptions>();
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Claims = new Dictionary<string, object> { ["sub"] = "1", ["scope"] = "quotes.write" },
            IssuedAt = api.Clock.UtcNow,
            NotBefore = api.Clock.UtcNow,
            Expires = api.Clock.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Convert.FromBase64String(api.SigningKey)), SecurityAlgorithms.HmacSha256)
        });
        using var client = api.CreateClient(token);

        // Act
        var response = await client.GetAsync("/api/auth/me");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
