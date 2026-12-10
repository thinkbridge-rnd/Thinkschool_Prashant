using System.Diagnostics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace QuotesApi.Infrastructure;

/// <summary>
/// OpenTelemetry tracing. Every request becomes one trace: a server span for the request, with a
/// child span for each EF Core query and each outbound HTTP call. Spans go to an OTLP collector
/// (Jaeger, Aspire dashboard); the endpoint is OTEL_EXPORTER_OTLP_ENDPOINT, default http://localhost:4317.
/// </summary>
public static class Tracing
{
    public const string ServiceName = "QuotesApi";

    /// <summary>Our own spans, for work no library instruments (password hashing, token rotation).</summary>
    public static readonly ActivitySource Source = new(ServiceName);

    public static IServiceCollection AddTracing(this IServiceCollection services)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing => tracing
                .AddSource(ServiceName)
                .AddAspNetCoreInstrumentation()
                .AddEntityFrameworkCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddOtlpExporter());

        return services;
    }
}
