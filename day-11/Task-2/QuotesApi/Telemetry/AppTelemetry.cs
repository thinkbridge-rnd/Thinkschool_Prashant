using System.Diagnostics;

namespace QuotesApi.Telemetry;

/// <summary>
/// The one place that names our traces. <see cref="Source"/> creates custom spans (Activities) for work
/// the automatic instrumentation can't see, such as CPU-heavy password hashing. The name must also be
/// registered with <c>AddSource(AppTelemetry.ServiceName)</c> in Program.cs, otherwise the spans are dropped.
/// </summary>
public static class AppTelemetry
{
    public const string ServiceName = "QuotesApi";

    public static readonly ActivitySource Source = new(ServiceName);
}
