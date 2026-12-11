using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Middleware;

/// <summary>
/// Correlation ID: every log entry during a request carries the same TraceId, the OpenTelemetry
/// trace ID of the request's span, so a log line leads straight to its trace in Jaeger.
/// </summary>
public sealed class TraceIdLoggingMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;
        using (LogContext.PushProperty("TraceId", traceId))
            await next(context);
    }
}
