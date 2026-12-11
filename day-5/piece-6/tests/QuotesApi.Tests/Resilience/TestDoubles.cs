using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace QuotesApi.Tests.Resilience;

/// <summary>
/// Stands in for the network: the resilience pipeline is real, only the last hop is scripted.
/// <c>Respond(attempt)</c> decides what attempt number N (1-based) gets: a status code, a hang, or an exception.
/// </summary>
public sealed class ScriptedHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private int _attempts;

    /// <summary>How many requests actually reached the "network".</summary>
    public int Attempts => _attempts;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => respond(Interlocked.Increment(ref _attempts), cancellationToken);

    /// <summary>Returns the given status codes in order; the last one repeats.</summary>
    public static ScriptedHandler Statuses(params HttpStatusCode[] codes) => new((attempt, _) =>
        Task.FromResult(new HttpResponseMessage(codes[Math.Min(attempt, codes.Length) - 1])));
}

/// <summary>Collects log entries (for assertions) and echoes them to the test output (to read the retry logs).</summary>
public sealed class CapturingLoggerProvider(ITestOutputHelper output) : ILoggerProvider
{
    public ConcurrentQueue<(LogLevel Level, string Category, string Message)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

    public IEnumerable<string> Messages(LogLevel level) =>
        Entries.Where(e => e.Level == level && e.Category == "QuotesApi.HttpResilience").Select(e => e.Message);

    public void Dispose() { }

    private sealed class CapturingLogger(string category, CapturingLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (category != "QuotesApi.HttpResilience")
                return; // only our resilience lines: Polly's own telemetry would double every event
            var message = formatter(state, exception);
            provider.Entries.Enqueue((logLevel, category, message));
            var level = logLevel switch
            {
                LogLevel.Warning => "WRN", LogLevel.Error => "ERR", LogLevel.Information => "INF", _ => logLevel.ToString()
            };
            try { provider._output.WriteLine($"[{DateTime.Now:HH:mm:ss.fff} {level}] {category}: {message}"); }
            catch (InvalidOperationException) { /* test already finished */ }
        }
    }

    private readonly ITestOutputHelper _output = output;
}
