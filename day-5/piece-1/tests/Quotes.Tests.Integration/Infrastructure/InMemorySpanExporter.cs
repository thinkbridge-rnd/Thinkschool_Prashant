using System.Collections.Concurrent;
using System.Diagnostics;
using OpenTelemetry;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>Keeps every finished span the app exports, so a test can inspect the trace tree.</summary>
public sealed class InMemorySpanExporter : BaseExporter<Activity>
{
    private readonly ConcurrentQueue<Activity> _spans = new();

    public IReadOnlyList<Activity> Spans => _spans.ToArray();

    public override ExportResult Export(in Batch<Activity> batch)
    {
        foreach (var span in batch)
            _spans.Enqueue(span);
        return ExportResult.Success;
    }
}
