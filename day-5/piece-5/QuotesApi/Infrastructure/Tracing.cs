using System.Diagnostics;

namespace QuotesApi.Infrastructure;

/// <summary>
/// The service name and our own <see cref="ActivitySource"/>. The OpenTelemetry pipeline that
/// exports these spans (OTLP and Azure Monitor) is set up in <see cref="Telemetry"/>.
/// </summary>
public static class Tracing
{
    public const string ServiceName = "QuotesApi";

    /// <summary>Our own spans, for work no library instruments (password hashing, token rotation).</summary>
    public static readonly ActivitySource Source = new(ServiceName);
}
