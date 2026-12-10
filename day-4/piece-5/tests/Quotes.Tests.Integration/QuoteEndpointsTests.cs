using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration;

/// <summary>/api/quotes: every endpoint, success and failure. Each test owns its app and database.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class QuoteEndpointsTests(SqlServerFixture sqlServer)
{
    // ----- GET /api/quotes -----

    [Fact]
    public async Task GetQuotes_EmptyDatabase_Returns200WithEmptyPage()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<PagedQuotesResponse>();
        page!.TotalCount.Should().Be(0);
        page.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetQuotes_InvalidPageAndSize_Returns400ProblemDetailsForBothFields()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes?page=0&size=500");

        // Assert
        var problem = await AssertValidationProblemAsync(response);
        problem.Errors.Keys.Should().BeEquivalentTo("page", "size");
    }

    // ----- GET /api/quotes/{id} -----

    [Fact]
    public async Task GetQuoteById_ExistingQuote_Returns200WithTheQuote()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var writer = api.CreateClient(login.AccessToken);
        var created = await (await writer.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Begin at once to live.")))
            .Content.ReadFromJsonAsync<QuoteResponse>();
        using var reader = api.CreateClient(); // reading is public

        // Act
        var response = await reader.GetAsync($"/api/quotes/{created!.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<QuoteResponse>())
            .Should().Be(new QuoteResponse(created.Id, "Seneca", "Begin at once to live."));
    }

    [Fact]
    public async Task GetQuoteById_MissingQuote_Returns404()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes/12345");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetQuoteById_IdZero_Returns400ProblemDetails()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes/0");

        // Assert
        var problem = await AssertValidationProblemAsync(response);
        problem.Errors.Should().ContainKey("id");
    }

    // ----- POST /api/quotes -----

    [Fact]
    public async Task CreateQuote_WithoutToken_Returns401AndSavesNothing()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Text"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle(h => h.Scheme == "Bearer");
        (await api.QueryDbAsync(db => db.Quotes.CountAsync())).Should().Be(0);
    }

    [Fact]
    public async Task CreateQuote_ValidRequestWithToken_Returns201WithLocationAndSavesIt()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("  Seneca  ", "  Begin at once to live.  "));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<QuoteResponse>();
        created!.Author.Should().Be("Seneca");
        response.Headers.Location!.ToString().Should().Be($"/api/quotes/{created.Id}");
        var saved = await api.QueryDbAsync(db => db.Quotes.SingleAsync());
        saved.Text.Should().Be("Begin at once to live.");
        saved.OwnerId.Should().StartWith("local:");
    }

    [Fact]
    public async Task CreateQuote_InvalidBody_Returns400ProblemDetailsWithFieldErrors()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("", new string('x', 1001)));

        // Assert
        var problem = await AssertValidationProblemAsync(response);
        problem.Errors["author"].Should().ContainSingle().Which.Should().Be("Author is required.");
        problem.Errors["text"].Should().ContainSingle().Which.Should().Be("Text cannot exceed 1000 characters.");
        (await api.QueryDbAsync(db => db.Quotes.CountAsync())).Should().Be(0);
    }

    // ----- DELETE /api/quotes/{id} -----

    [Fact]
    public async Task DeleteQuote_OwnQuote_Returns204AndQuoteIsGone()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);
        var id = await CreateQuoteAsync(client);

        // Act
        var response = await client.DeleteAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/quotes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_WithoutToken_Returns401AndQuoteIsKept()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var owner = api.CreateClient(login.AccessToken);
        var id = await CreateQuoteAsync(owner);
        using var anonymous = api.CreateClient();

        // Act
        var response = await anonymous.DeleteAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonymous.GetAsync($"/api/quotes/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteQuote_SomeoneElsesQuote_Returns403AndQuoteIsKept()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var ownerLogin = await api.LoginAsync(QuotesApiFactory.UserEmail);
        var otherLogin = await api.LoginAsync(QuotesApiFactory.OtherUserEmail);
        using var owner = api.CreateClient(ownerLogin.AccessToken);
        using var other = api.CreateClient(otherLogin.AccessToken);
        var id = await CreateQuoteAsync(owner);

        // Act
        var response = await other.DeleteAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await owner.GetAsync($"/api/quotes/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteQuote_ModeratorDeletesSomeoneElsesQuote_Returns204AndQuoteIsGone()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var ownerLogin = await api.LoginAsync(QuotesApiFactory.UserEmail);
        var moderatorLogin = await api.LoginAsync(QuotesApiFactory.ModeratorEmail);
        using var owner = api.CreateClient(ownerLogin.AccessToken);
        using var moderator = api.CreateClient(moderatorLogin.AccessToken);
        var id = await CreateQuoteAsync(owner);

        // Act
        var response = await moderator.DeleteAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await owner.GetAsync($"/api/quotes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_MissingQuote_Returns404()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var response = await client.DeleteAsync("/api/quotes/12345");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ----- Helpers -----

    private static async Task<int> CreateQuoteAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Begin at once to live."));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }

    /// <summary>400, problem+json content type, RFC 7807 shape with an "errors" map.</summary>
    private static async Task<HttpValidationProblemDetails> AssertValidationProblemAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Status.Should().Be(400);
        problem.Title.Should().NotBeNullOrWhiteSpace();
        problem.Errors.Should().NotBeEmpty();
        return problem;
    }
}
