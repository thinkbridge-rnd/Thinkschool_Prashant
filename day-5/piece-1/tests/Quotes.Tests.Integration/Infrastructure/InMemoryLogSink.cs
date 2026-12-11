using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Captures every Serilog event the app writes. Program.cs uses ReadFrom.Services, so registering this
/// as an ILogEventSink adds it next to the console sink, after the same level filters.
/// </summary>
public sealed class InMemoryLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyList<LogEvent> Events => [.. _events];

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
}
