using System.Net;
using System.Net.Http.Json;
using Quotes.Tests.Integration.Infrastructure;
using Serilog.Events;
using QuotesApi.DTOs;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

/// <summary>
/// The two logging rules: every line of one request shares a TraceId (correlated), and values are
/// separate properties, not text baked into the message (structured). Plus the per-category levels.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LoggingTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task CreateQuote_LogsQuoteIdAndUserIdAsStructuredProperties()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var id = await CreateQuoteAsync(client);

        // Assert
        var created = api.Logs.Events.Single(e => e.MessageTemplate.Text == "Created quote {QuoteId} for user {UserId}");
        Scalar(created, "QuoteId").Should().Be(id);
        Scalar(created, "UserId").Should().Be("local:1");
        created.Level.Should().Be(LogEventLevel.Information);
    }

    [Fact]
    public async Task OneRequest_EveryLogLineSharesOneTraceId_AndTwoRequestsGetDifferentOnes()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act: two separate requests
        var first = await CreateQuoteAsync(client);
        var second = await CreateQuoteAsync(client);

        // Assert: the endpoint's line, the repository's line and the request summary line of each
        // request carry the same TraceId; the two requests' TraceIds differ.
        var firstTrace = TraceIdOf(api, first);
        var secondTrace = TraceIdOf(api, second);
        firstTrace.Should().NotBeNullOrEmpty();
        secondTrace.Should().NotBe(firstTrace);

        var firstRequestLines = api.Logs.Events.Where(e => TraceId(e) == firstTrace).ToList();
        firstRequestLines.Select(e => e.MessageTemplate.Text).Should().Contain(
        [
            "Created quote with ID {QuoteId}",                 // QuoteRepository
            "Created quote {QuoteId} for user {UserId}",      // endpoint
        ]);
        firstRequestLines.Should().Contain(e => e.Properties.ContainsKey("StatusCode") && Scalar(e, "StatusCode")!.Equals(201),
            "UseSerilogRequestLogging writes one summary line per request, inside the same TraceId scope");
    }

    [Fact]
    public async Task EveryLogLineWrittenDuringARequest_HasATraceId()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        await CreateQuoteAsync(client);
        await client.DeleteAsync("/api/quotes/99999"); // logs a warning: not found

        // Assert: our own code's lines (not startup lines, which belong to no request) all have one
        var ownRequestLines = api.Logs.Events
            .Where(e => SourceContext(e).StartsWith("QuotesApi", StringComparison.Ordinal))
            .ToList();
        ownRequestLines.Should().NotBeEmpty();
        ownRequestLines.Should().OnlyContain(e => !string.IsNullOrEmpty(TraceId(e)));
    }

    [Fact]
    public async Task MicrosoftAspNetCore_LogsOnlyWarningsAndAbove()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act: requests that make ASP.NET Core write lots of Information lines by default
        await CreateQuoteAsync(client);
        await client.GetAsync("/api/quotes");

        // Assert
        api.Logs.Events
            .Should().NotContain(e => SourceContext(e).StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
                                      && e.Level < LogEventLevel.Warning);
        api.Logs.Events
            .Where(e => SourceContext(e) == "Microsoft.EntityFrameworkCore.Database.Command")
            .Should().BeEmpty("SQL is logged only in Development");
    }

    private static async Task<int> CreateQuoteAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Begin at once to live."));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;
    }

    private static string? TraceIdOf(QuotesApiFactory api, int quoteId) =>
        TraceId(api.Logs.Events.Single(e =>
            e.MessageTemplate.Text == "Created quote {QuoteId} for user {UserId}" && quoteId.Equals(Scalar(e, "QuoteId"))));

    private static string? TraceId(LogEvent e) => Scalar(e, "TraceId") as string;

    private static string SourceContext(LogEvent e) => Scalar(e, "SourceContext") as string ?? "";

    private static object? Scalar(LogEvent e, string property) =>
        e.Properties.TryGetValue(property, out var value) && value is ScalarValue scalar ? scalar.Value : null;
}
