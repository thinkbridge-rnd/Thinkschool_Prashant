using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.DTOs;
using QuotesApi.Models;

namespace Quotes.Tests.Integration;

/// <summary>
/// GET /api/authors (Day 5). Besides the response, the test reads the request's trace and counts the
/// SQL queries in it: the number must not grow with the number of authors. This is the N+1 found in
/// Jaeger, turned into a test, so it cannot come back unnoticed.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AuthorsEndpointTests(SqlServerFixture sqlServer)
{
    private const int Authors = 10;
    private const int QuotesPerAuthor = 2;

    [Fact]
    public async Task GetAuthors_ReturnsEachAuthorWithCountAndLatestQuote()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        await SeedAsync(api);
        using var client = api.CreateClient();

        // Act
        var authors = await client.GetFromJsonAsync<AuthorSummaryResponse[]>("/api/authors");

        // Assert
        authors.Should().HaveCount(Authors);
        authors!.Select(a => a.Author).Should().BeInAscendingOrder(StringComparer.Ordinal);
        authors.Should().AllSatisfy(a => a.QuoteCount.Should().Be(QuotesPerAuthor));
        authors[0].Should().Be(new AuthorSummaryResponse("Author 01", QuotesPerAuthor, "Quote 2 of Author 01"));
    }

    [Fact]
    public async Task GetAuthors_RunsOneSqlQuery_WhateverTheNumberOfAuthors()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        await SeedAsync(api);
        using var client = api.CreateClient();
        var traceId = ActivityTraceId.CreateRandom();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/authors");
        request.Headers.Add("traceparent", $"00-{traceId.ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var trace = await TraceAsync(api, traceId);
        var sqlQueries = trace.Count(s => s.Source.Name.Contains("EntityFrameworkCore", StringComparison.Ordinal));

        // N+1 would be 1 + 2 × 10 = 21 here, and 201 for 100 authors.
        sqlQueries.Should().Be(1, "the summaries must come from one grouped query, not one query per author");

        var useCase = trace.Single(s => s.DisplayName == "get-author-summaries");
        useCase.GetTagItem("authors.count").Should().Be(Authors);
    }

    /// <summary>10 authors × 2 quotes, inserted straight into this test's database.</summary>
    private static Task SeedAsync(QuotesApiFactory api) => api.QueryDbAsync(async db =>
    {
        for (var a = 1; a <= Authors; a++)
            for (var q = 1; q <= QuotesPerAuthor; q++)
                db.Quotes.Add(Quote.Create($"Author {a:D2}", $"Quote {q} of Author {a:D2}", "local:1").Value!);
        return await db.SaveChangesAsync();
    });

    private static async Task<IReadOnlyList<Activity>> TraceAsync(QuotesApiFactory api, ActivityTraceId traceId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var spans = api.Traces.Spans.Where(s => s.TraceId == traceId).ToList();
            if (spans.Any(s => s.Kind == ActivityKind.Server))
                return spans;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException($"No request span was exported for trace {traceId}.");
    }
}
