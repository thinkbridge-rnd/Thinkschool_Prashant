using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace QuotesApi.Infrastructure;

/// <summary>Names of the API's outbound HttpClients (IHttpClientFactory named clients).</summary>
public static class HttpClientNames
{
    /// <summary>
    /// Entra ID: the JWT bearer handler downloads {Authority}/.well-known/openid-configuration and the
    /// signing keys (JWKS) from login.microsoftonline.com. The API's only outbound HTTP dependency.
    /// </summary>
    public const string EntraIdMetadata = "entra-id-metadata";
}

/// <summary>
/// Day 5 Piece 6: Polly resilience for outbound HTTP, through Microsoft.Extensions.Http.Resilience
/// (Polly v8 strategies as an HttpClient message handler).
/// </summary>
public static class HttpResilienceExtensions
{
    private const string LoggerCategory = "QuotesApi.HttpResilience";

    /// <summary>
    /// Registers the HttpResilience options once (bound, validated at startup). Safe to call repeatedly.
    /// </summary>
    public static IServiceCollection AddHttpResilienceOptions(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<HttpResilienceOptions>()
            .Bind(configuration.GetSection(HttpResilienceOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<HttpResilienceOptions>, HttpResilienceOptionsValidator>());
        return services;
    }

    /// <summary>
    /// AddHttpClient(name) + AddResilienceHandler("default", ...). The pipeline, outermost first:
    /// <code>
    /// total timeout (10 s)          caps the whole call: every attempt + every backoff delay
    ///  └ retry (3, exponential, jitter)   retries 5xx, 408, 429, HttpRequestException, attempt timeouts
    ///     └ circuit breaker (50 % / 30 s)  counts each attempt; when open, fails fast without calling
    ///        └ attempt timeout (3 s)       one hung attempt becomes a retry, not a 10 s wait
    ///           └ HttpClient → network
    /// </code>
    /// Every retry, timeout and circuit change is logged. Nothing is caught: when the pipeline gives up,
    /// the last exception (or the last error response) reaches the caller.
    /// </summary>
    public static IHttpClientBuilder AddResilientHttpClient(this IServiceCollection services, string name)
    {
        var client = services.AddHttpClient(name);
        client
            // A client from the factory may be held for the app's lifetime (the JWT handler keeps one).
            // Recycling pooled connections every 5 minutes still picks up DNS changes.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            })
            // The pipeline enforces the timeouts; HttpClient's own 100 s default must not cut in first.
            .ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan)
            // Added BEFORE the resilience handler = outermost: it sees the final outcome, after all retries.
            .AddHttpMessageHandler(sp => new FinalOutcomeLoggingHandler(
                name, sp.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory)));
        client
            .AddResilienceHandler("default", (pipeline, context) =>
            {
                var options = context.ServiceProvider.GetRequiredService<IOptions<HttpResilienceOptions>>().Value;
                var logger = context.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);

                pipeline
                    .AddTimeout(new HttpTimeoutStrategyOptions
                    {
                        Name = "total-timeout",
                        Timeout = options.TotalTimeout,
                        OnTimeout = args =>
                        {
                            logger.LogError(
                                "HTTP {Client}: gave up after the total timeout of {Timeout}",
                                name, args.Timeout);
                            return default;
                        }
                    })
                    .AddRetry(new HttpRetryStrategyOptions
                    {
                        Name = "retry",
                        MaxRetryAttempts = options.MaxRetryAttempts,
                        BackoffType = DelayBackoffType.Exponential,
                        UseJitter = true,               // spreads retries so callers don't retry in lockstep
                        Delay = options.RetryBaseDelay,
                        // Default ShouldHandle: 5xx, 408, 429, HttpRequestException, TimeoutRejectedException.
                        // A 429/503 Retry-After header is honoured (ShouldRetryAfterHeader = true).
                        OnRetry = args =>
                        {
                            // No exception object: a stack trace on every retry is noise. The type and
                            // message are in {Outcome}; the full exception is logged when the pipeline gives up.
                            logger.LogWarning(
                                "HTTP {Client}: retry {Retry} of {MaxRetries} in {Delay} ms after {Outcome}",
                                name,
                                args.AttemptNumber + 1,
                                options.MaxRetryAttempts,
                                (int)args.RetryDelay.TotalMilliseconds,
                                Describe(args.Outcome));
                            return default;
                        }
                    })
                    .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                    {
                        Name = "circuit-breaker",
                        FailureRatio = options.FailureRatio,
                        SamplingDuration = options.SamplingDuration,
                        MinimumThroughput = options.MinimumThroughput,
                        BreakDuration = options.BreakDuration,
                        OnOpened = args =>
                        {
                            logger.LogError(
                                args.Outcome.Exception,
                                "HTTP {Client}: circuit OPENED for {BreakDuration} after {Outcome}; calls fail fast until then",
                                name, args.BreakDuration, Describe(args.Outcome));
                            return default;
                        },
                        OnHalfOpened = _ =>
                        {
                            logger.LogWarning("HTTP {Client}: circuit half-open, letting one trial call through", name);
                            return default;
                        },
                        OnClosed = _ =>
                        {
                            logger.LogInformation("HTTP {Client}: circuit closed, calls flow normally again", name);
                            return default;
                        }
                    })
                    .AddTimeout(new HttpTimeoutStrategyOptions
                    {
                        Name = "attempt-timeout",
                        Timeout = options.AttemptTimeout,
                        OnTimeout = args =>
                        {
                            logger.LogWarning("HTTP {Client}: attempt timed out after {Timeout}", name, args.Timeout);
                            return default;
                        }
                    });
            });
        return client;
    }

    private static string Describe(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is { } ex
            ? $"{ex.GetType().Name}: {ex.Message}"
            : $"HTTP {(int)outcome.Result!.StatusCode} {outcome.Result.StatusCode}";
}
