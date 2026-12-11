using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using Serilog.Events;
using QuotesApi.DTOs;

namespace Quotes.Tests.Integration;

/// <summary>
/// OpenTelemetry: each request is one trace, EF Core queries are child spans of the request span,
/// our own spans cover the work no library instruments, and log lines carry the trace's ID.
/// Requests send a W3C traceparent header, so each test knows its trace ID up front.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class TracingTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task CreateQuote_IsOneTrace_WithEachEfQueryNestedUnderTheRequestSpan()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act
        var (response, traceId) = await SendTracedAsync(
            client, "/api/quotes", new CreateQuoteRequest("Seneca", "Begin at once to live."));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var trace = await TraceAsync(api, traceId);
        var request = RequestSpan(trace);
        request.GetTagItem("http.route").Should().Be("api/quotes"); // QuotesController's [Route("api/quotes")] template
        request.GetTagItem("http.response.status_code").Should().Be(201);

        var queries = trace.Where(IsEfQuery).ToList();
        queries.Should().HaveCountGreaterThanOrEqualTo(2, "the session check and the INSERT are separate queries");
        queries.Should().OnlyContain(q => q.ParentSpanId == request.SpanId);
    }

    [Fact]
    public async Task LogLinesOfARequest_CarryTheTraceIdOfItsTrace()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient(login.AccessToken);

        // Act: no traceparent header, as from a normal client: the app starts the trace itself
        var response = await client.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Begin at once to live."));
        var id = (await response.Content.ReadFromJsonAsync<QuoteResponse>())!.Id;

        // Assert: the TraceId on the log line finds the request's trace
        var log = api.Logs.Events.Single(e =>
            e.MessageTemplate.Text == "Created quote {QuoteId} for user {UserId}" && id.Equals(Scalar(e, "QuoteId")));
        var logTraceId = Scalar(log, "TraceId") as string;
        logTraceId.Should().MatchRegex("^[0-9a-f]{32}$", "it is the W3C trace ID, not ASP.NET Core's request ID");

        var trace = await TraceAsync(api, ActivityTraceId.CreateFromString(logTraceId));
        RequestSpan(trace).GetTagItem("http.route").Should().Be("api/quotes");
    }

    [Fact]
    public async Task Login_PasswordCheck_IsACustomSpanUnderTheRequest_TaggedWithTheUserId()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        await api.SeedUserAsync();
        var userId = await api.QueryDbAsync(db =>
            db.Users.Where(u => u.Email == QuotesApiFactory.UserEmail).Select(u => u.Id).SingleAsync());
        using var client = api.CreateClient();

        // Act
        var (response, traceId) = await SendTracedAsync(
            client, "/api/auth/login", new LoginRequest(QuotesApiFactory.UserEmail, QuotesApiFactory.Password));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var trace = await TraceAsync(api, traceId);
        var verify = OwnSpan(trace, "verify-password");
        verify.ParentSpanId.Should().Be(RequestSpan(trace).SpanId);
        verify.GetTagItem("user.id").Should().Be(userId);
        verify.GetTagItem("auth.password_valid").Should().Be(true);
    }

    [Fact]
    public async Task Refresh_RotationIsACustomSpan_WithItsQueriesInside_AndTheOutcomeTagged()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();
        var body = new RefreshTokenRequest(login.RefreshToken);

        // Act: rotate once, then present the same (now used) token again
        var (rotated, rotatedTraceId) = await SendTracedAsync(client, "/api/auth/refresh", body);
        var (reused, reusedTraceId) = await SendTracedAsync(client, "/api/auth/refresh", body);

        // Assert
        rotated.StatusCode.Should().Be(HttpStatusCode.OK);
        var trace = await TraceAsync(api, rotatedTraceId);
        var rotation = OwnSpan(trace, "rotate-refresh-token");
        rotation.ParentSpanId.Should().Be(RequestSpan(trace).SpanId);
        rotation.GetTagItem("refresh_token.outcome").Should().Be("rotated");
        trace.Where(IsEfQuery).Should().Contain(q => q.ParentSpanId == rotation.SpanId,
            "the rotation's SELECT, UPDATE and INSERT run inside its span");

        // The 401 says nothing; the trace says why.
        reused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        OwnSpan(await TraceAsync(api, reusedTraceId), "rotate-refresh-token")
            .GetTagItem("refresh_token.outcome").Should().Be("reused");
    }

    /// <summary>POSTs with a traceparent header carrying a new random trace ID, and returns that ID.</summary>
    private static async Task<(HttpResponseMessage Response, ActivityTraceId TraceId)> SendTracedAsync(
        HttpClient client, string url, object body)
    {
        var traceId = ActivityTraceId.CreateRandom();
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("traceparent", $"00-{traceId.ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        return (await client.SendAsync(request), traceId);
    }

    /// <summary>All spans of one trace. The request span ends just after the response is sent, so wait for it.</summary>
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

    private static Activity RequestSpan(IEnumerable<Activity> trace) => trace.Single(s => s.Kind == ActivityKind.Server);

    private static Activity OwnSpan(IEnumerable<Activity> trace, string name) =>
        trace.Single(s => s.Source.Name == QuotesApi.Telemetry.Tracing.ServiceName && s.DisplayName == name);

    private static bool IsEfQuery(Activity span) =>
        span.Source.Name.Contains("EntityFrameworkCore", StringComparison.Ordinal);

    private static object? Scalar(LogEvent e, string property) =>
        e.Properties.TryGetValue(property, out var value) && value is ScalarValue scalar ? scalar.Value : null;
}
