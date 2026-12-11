using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using QuotesApi.Infrastructure;
using Xunit.Abstractions;

namespace QuotesApi.Tests.Resilience;

/// <summary>
/// Day 5 Piece 6: force transient failures and watch the REAL pipeline from AddResilientHttpClient
/// (the one the Entra ID metadata client uses) retry, time out, open its circuit, and log every step.
/// Only the network is replaced (ScriptedHandler). Delays are shortened so the tests run in seconds;
/// the structure (3 retries, exponential + jitter, breaker, two timeouts) is the production one.
/// </summary>
public sealed class HttpResilienceTests(ITestOutputHelper output)
{
    private const string ClientName = "test-dependency";
    private static readonly Uri Url = new("https://dependency.test/.well-known/openid-configuration");

    /// <summary>Production values except the times: 100 ms base delay instead of 1 s, etc.</summary>
    private static readonly Dictionary<string, string?> FastSettings = new()
    {
        ["HttpResilience:MaxRetryAttempts"] = "3",
        ["HttpResilience:RetryBaseDelay"] = "00:00:00.100",
        ["HttpResilience:FailureRatio"] = "0.5",
        ["HttpResilience:SamplingDuration"] = "00:00:30",
        ["HttpResilience:MinimumThroughput"] = "5",
        ["HttpResilience:BreakDuration"] = "00:00:15",
        ["HttpResilience:TotalTimeout"] = "00:00:10",
        ["HttpResilience:AttemptTimeout"] = "00:00:00.500",
    };

    private (HttpClient Client, CapturingLoggerProvider Logs) Build(ScriptedHandler network)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(FastSettings).Build();
        var logs = new CapturingLoggerProvider(output);

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(logs).SetMinimumLevel(LogLevel.Debug));
        services.AddHttpResilienceOptions(configuration);
        services.AddResilientHttpClient(ClientName)              // the app's real registration
            .ConfigurePrimaryHttpMessageHandler(() => network);   // ...with the network replaced

        var client = services.BuildServiceProvider()
            .GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);
        return (client, logs);
    }

    [Fact]
    public async Task Transient_503s_are_retried_with_backoff_and_the_call_then_succeeds()
    {
        // Forced transient failure: the dependency is "briefly down" for two attempts.
        var network = ScriptedHandler.Statuses(
            HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var (client, logs) = Build(network);

        using var response = await client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "the third attempt succeeds");
        network.Attempts.Should().Be(3, "1 call + 2 retries");
        logs.Messages(LogLevel.Warning).Should().HaveCount(2).And.AllSatisfy(m =>
            m.Should().MatchRegex(@"^HTTP test-dependency: retry [12] of 3 in \d+ ms after HTTP 503 ServiceUnavailable$"));
        logs.Messages(LogLevel.Error).Should().BeEmpty("the call succeeded in the end");
    }

    [Fact]
    public async Task When_every_retry_fails_the_last_error_reaches_the_caller_and_is_logged()
    {
        var network = ScriptedHandler.Statuses(HttpStatusCode.ServiceUnavailable); // down for good
        var (client, logs) = Build(network);

        using var response = await client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable, "the failure is returned, not swallowed");
        network.Attempts.Should().Be(4, "1 call + 3 retries");
        logs.Messages(LogLevel.Warning).Should().HaveCount(3, "every retry is logged");
        logs.Messages(LogLevel.Error).Should().ContainSingle(m =>
            m.Contains("failed with 503") && m.Contains("(retries included)"));
    }

    [Fact]
    public async Task A_hung_attempt_times_out_and_is_retried()
    {
        // Attempt 1 never answers (until cancelled); attempt 2 answers at once.
        var network = new ScriptedHandler(async (attempt, ct) =>
        {
            if (attempt == 1)
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var (client, logs) = Build(network);

        using var response = await client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        network.Attempts.Should().Be(2);
        logs.Messages(LogLevel.Warning).Should().Contain(m => m.Contains("attempt timed out after 00:00:00.5"))
            .And.Contain(m => m.Contains("retry 1 of 3") && m.Contains(nameof(TimeoutRejectedException)));
    }

    [Fact]
    public async Task A_non_transient_400_is_not_retried()
    {
        var network = ScriptedHandler.Statuses(HttpStatusCode.BadRequest);
        var (client, logs) = Build(network);

        using var response = await client.GetAsync(Url);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        network.Attempts.Should().Be(1, "asking again would get the same 400");
        logs.Messages(LogLevel.Warning).Should().BeEmpty();
        logs.Messages(LogLevel.Error).Should().ContainSingle(m => m.Contains("failed with 400"));
    }

    [Fact]
    public async Task Repeated_failures_open_the_circuit_and_later_calls_fail_fast_without_touching_the_network()
    {
        var network = ScriptedHandler.Statuses(HttpStatusCode.ServiceUnavailable);
        var (client, logs) = Build(network);

        // Call 1: 4 failed attempts (1 + 3 retries). Not enough yet: the breaker needs 5 (MinimumThroughput).
        (await client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        // Call 2: its first attempt is the 5th failure in the window -> 100 % >= 50 % -> circuit opens;
        // the retry then hits the open circuit, which is not retried.
        var call2 = () => client.GetAsync(Url);
        await call2.Should().ThrowAsync<BrokenCircuitException>();
        var attemptsBeforeCall3 = network.Attempts;

        // Call 3: fails immediately, nothing is sent.
        var call3 = () => client.GetAsync(Url);
        await call3.Should().ThrowAsync<BrokenCircuitException>();

        network.Attempts.Should().Be(attemptsBeforeCall3, "an open circuit does not call the dependency");
        logs.Messages(LogLevel.Error).Should().Contain(m => m.Contains("circuit OPENED for 00:00:15"))
            .And.Contain(m => m.Contains("circuit is now open"), "the fast failure is still logged");
    }
}
