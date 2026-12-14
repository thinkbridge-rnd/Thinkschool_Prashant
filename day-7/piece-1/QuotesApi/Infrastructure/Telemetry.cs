using System.Diagnostics;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace QuotesApi.Infrastructure;

/// <summary>
/// One OpenTelemetry pipeline, two destinations.
/// <list type="bullet">
/// <item>OTLP (Jaeger / Aspire dashboard): traces, as in Day 4 Piece 5. Address from OTEL_EXPORTER_OTLP_ENDPOINT.</item>
/// <item>Azure Monitor (Application Insights): traces, metrics and logs, only when a connection string is
/// configured. It comes from Key Vault (secret <c>AzureMonitor--ConnectionString</c>), never from a file.</item>
/// </list>
/// </summary>
public static class Telemetry
{
    public const string ConnectionStringKey = "AzureMonitor:ConnectionString";

    /// <summary>
    /// The standard Azure name (Day 5 Piece 5). In Azure Container Apps it is set on the container from a
    /// secret (infra/resources.bicep), so the value never sits in a file or in the image.
    /// </summary>
    public const string StandardConnectionStringVariable = "APPLICATIONINSIGHTS_CONNECTION_STRING";

    /// <summary>
    /// AzureMonitor:ConnectionString (Key Vault, Day 4 Piece 6) if set, otherwise
    /// APPLICATIONINSIGHTS_CONNECTION_STRING. Null when neither is set: then only the OTLP exporter runs,
    /// which is how the app keeps working locally without Application Insights.
    /// </summary>
    public static string? GetConnectionString(IConfiguration configuration)
    {
        var fromKeyVault = configuration[ConnectionStringKey];
        return !string.IsNullOrWhiteSpace(fromKeyVault)
            ? fromKeyVault
            : configuration[StandardConnectionStringVariable];
    }

    public static IServiceCollection AddTelemetry(
        this IServiceCollection services, string? azureMonitorConnectionString)
    {
        var useAzureMonitor = !string.IsNullOrWhiteSpace(azureMonitorConnectionString);

        var otel = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(Tracing.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(Tracing.ServiceName)     // our own spans (verify-password, rotate-refresh-token)
                    .AddAspNetCoreInstrumentation()     // must stay: we reference a newer version than the distro's
                    .AddHttpClientInstrumentation()     // same reason
                    .AddOtlpExporter();

                // The Azure Monitor distro already traces SQL through its built-in SqlClient instrumentation.
                // EF Core spans on top would record every query twice (two dependency rows, double cost),
                // so EF Core instrumentation is only used when Azure Monitor is off.
                if (!useAzureMonitor)
                    tracing.AddEntityFrameworkCoreInstrumentation();
            });

        if (useAzureMonitor)
        {
            // Registered before UseAzureMonitor so it runs before the Azure Monitor log exporter.
            otel.WithLogging(logging => logging.AddProcessor(new SampledFlagLogProcessor()));

            // Exports traces (requests + dependencies), metrics (request rate/duration, runtime) and
            // logs (every ILogger entry, which Serilog forwards; see Program.cs) to Application Insights.
            // Default sampling: rate-limited, up to 5 traces/s. Override with OTEL_TRACES_SAMPLER(_ARG).
            otel.UseAzureMonitor(options => options.ConnectionString = azureMonitorConnectionString);
        }

        return services;
    }

    /// <summary>
    /// Works around a version mismatch: OpenTelemetry 1.21 marks new traces "sampled + random" (trace
    /// flags 03, W3C Trace Context Level 2), but the Azure Monitor exporter only exports a log written
    /// inside a trace when the flags are exactly "sampled" (01). Without this, every log line written
    /// during a request is dropped; only logs outside requests arrive. Verified with distro 1.6.0
    /// (exporter 1.8.3) and exporter 1.10.0. Only the flags change: trace and span IDs stay, so
    /// logs still link to their request. Unsampled logs (flag 00) stay unsampled.
    /// </summary>
    private sealed class SampledFlagLogProcessor : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord record)
        {
            if (record.TraceFlags.HasFlag(ActivityTraceFlags.Recorded))
                record.TraceFlags = ActivityTraceFlags.Recorded;
        }
    }
}
