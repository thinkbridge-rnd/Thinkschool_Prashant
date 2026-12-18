using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;

namespace QuotesApi.Extensions;

public static class ResilienceExtensions
{
    // Name of the HttpClient used for every call to Entra (OpenID metadata + signing keys).
    public const string EntraClientName = "entra-metadata";

    public static IServiceCollection AddEntraHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient(EntraClientName)
            // Pipeline order = outermost first: total timeout > retry > circuit breaker > per-attempt timeout.
            .AddResilienceHandler("default", (builder, context) =>
            {
                var logger = context.ServiceProvider
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("QuotesApi.Resilience.Entra");

                // 1) Total budget for the call INCLUDING all retries.
                builder.AddTimeout(TimeSpan.FromSeconds(10));

                // 2) 3 retries, exponential backoff (2s, 4s, 8s base) with jitter. Every retry is logged.
                builder.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 3,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromSeconds(1),
                    // Default ShouldHandle: network errors, timeouts, HTTP 5xx, 408 and 429.
                    OnRetry = args =>
                    {
                        logger.LogWarning(args.Outcome.Exception,
                            "Entra call failed (attempt {Attempt}, status {Status}); retrying in {Delay} ms",
                            args.AttemptNumber + 1,
                            args.Outcome.Result?.StatusCode,
                            (int)args.RetryDelay.TotalMilliseconds);
                        return default;
                    }
                });

                // 3) Stop hammering Entra when it is clearly down: open at 50% failures over 30 s.
                builder.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = 0.5,
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    MinimumThroughput = 5,                       // ignore the ratio until >= 5 calls were seen
                    BreakDuration = TimeSpan.FromSeconds(30),
                    OnOpened = args =>
                    {
                        logger.LogError(args.Outcome.Exception,
                            "Circuit OPEN for Entra: failing fast for {Duration} s", args.BreakDuration.TotalSeconds);
                        return default;
                    },
                    OnHalfOpened = _ =>
                    {
                        logger.LogWarning("Circuit HALF-OPEN for Entra: probing with one request");
                        return default;
                    },
                    OnClosed = _ =>
                    {
                        logger.LogInformation("Circuit CLOSED for Entra: calls are healthy again");
                        return default;
                    }
                });

                // 4) One attempt must not eat the whole budget, or retries would never get a chance.
                builder.AddTimeout(new HttpTimeoutStrategyOptions
                {
                    Timeout = TimeSpan.FromSeconds(3),
                    OnTimeout = args =>
                    {
                        logger.LogWarning("Entra attempt timed out after {Timeout} s", args.Timeout.TotalSeconds);
                        return default;
                    }
                });
            });

        return services;
    }
}
