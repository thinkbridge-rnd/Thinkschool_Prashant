using Microsoft.Extensions.Options;

namespace QuotesApi.Infrastructure;

/// <summary>
/// The "HttpResilience" section: one set of Polly settings for every outbound HttpClient
/// (Day 5 Piece 6). The defaults are the ones that work for most services:
/// 3 jittered exponential retries, a circuit that opens at 50 % failures over 30 s, 10 s in total.
/// Override any value in appsettings.json or with an environment variable (HttpResilience__TotalTimeout=00:00:20).
/// </summary>
public sealed record HttpResilienceOptions
{
    public const string SectionName = "HttpResilience";

    // ---- Retry ----------------------------------------------------------------------------------------
    /// <summary>Retries after the first attempt (so up to 4 calls in total).</summary>
    public int MaxRetryAttempts { get; init; } = 3;

    /// <summary>First backoff; doubles each retry (1 s, 2 s, 4 s) with random jitter on top.</summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(1);

    // ---- Circuit breaker ------------------------------------------------------------------------------
    /// <summary>Opens when at least this share of calls failed within SamplingDuration.</summary>
    public double FailureRatio { get; init; } = 0.5;

    public TimeSpan SamplingDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Calls needed in the window before the ratio counts. Polly's default is 100, which a
    /// low-traffic dependency (a few calls a minute) would never reach, so the circuit would never open.
    /// </summary>
    public int MinimumThroughput { get; init; } = 5;

    /// <summary>How long the circuit stays open (calls fail immediately) before one trial call.</summary>
    public TimeSpan BreakDuration { get; init; } = TimeSpan.FromSeconds(15);

    // ---- Timeouts -------------------------------------------------------------------------------------
    /// <summary>Upper bound for the whole call, all retries and backoff delays included.</summary>
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Upper bound for ONE attempt, so a hung connection becomes a retry instead of eating the total.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(3);
}

/// <summary>Rejects combinations that cannot work, at startup (ValidateOnStart) instead of on the first call.</summary>
public sealed class HttpResilienceOptionsValidator : IValidateOptions<HttpResilienceOptions>
{
    public ValidateOptionsResult Validate(string? name, HttpResilienceOptions o)
    {
        var errors = new List<string>();

        if (o.MaxRetryAttempts is < 0 or > 10)
            errors.Add("MaxRetryAttempts must be between 0 and 10.");
        if (o.RetryBaseDelay <= TimeSpan.Zero)
            errors.Add("RetryBaseDelay must be positive.");
        if (o.FailureRatio is <= 0 or > 1)
            errors.Add("FailureRatio must be greater than 0 and at most 1.");
        if (o.MinimumThroughput < 2)
            errors.Add("MinimumThroughput must be at least 2 (Polly's minimum).");
        if (o.BreakDuration < TimeSpan.FromMilliseconds(500))
            errors.Add("BreakDuration must be at least 500 ms (Polly's minimum).");
        if (o.AttemptTimeout <= TimeSpan.Zero || o.TotalTimeout <= TimeSpan.Zero)
            errors.Add("AttemptTimeout and TotalTimeout must be positive.");
        if (o.AttemptTimeout > o.TotalTimeout)
            errors.Add("AttemptTimeout must not exceed TotalTimeout.");
        // The same rule AddStandardResilienceHandler enforces: the sampling window must see at least two
        // full attempts, or a single slow attempt could decide the failure ratio on its own.
        if (o.SamplingDuration < 2 * o.AttemptTimeout)
            errors.Add("SamplingDuration must be at least twice AttemptTimeout.");

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors.Select(e => "Invalid HttpResilience configuration: " + e));
    }
}
