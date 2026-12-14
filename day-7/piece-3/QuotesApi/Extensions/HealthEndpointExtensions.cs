using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

/// <summary>
/// GET /health (Day 5 Piece 2). Two jobs:
/// <list type="bullet">
/// <item>Health: 200 when the app runs AND can reach SQL Server, 503 when the database check fails.</item>
/// <item>Identity: name, version, environment, OS and host name, so a response from
/// <c>docker run ... quotes-api:0.1.0</c> proves it is this app, this version, running in Linux in a container.</item>
/// </list>
/// Anonymous: the fallback policy requires a user everywhere else, but a load balancer or
/// orchestrator probing health has no token.
/// </summary>
public static class HealthEndpointExtensions
{
    private const string DatabaseCheck = "database";

    public static IServiceCollection AddApiHealthChecks(this IServiceCollection services)
    {
        // Runs a cheap "can I connect" against QuotesDbContext's SQL Server (no query on our tables).
        services.AddHealthChecks().AddDbContextCheck<QuotesDbContext>(DatabaseCheck);
        return services;
    }

    public static IEndpointRouteBuilder MapHealthEndpoint(this IEndpointRouteBuilder app)
    {
        var version = typeof(HealthEndpointExtensions).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0]; // drop the "+<commit hash>" the SDK appends

        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = (context, report) =>
            {
                var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
                return context.Response.WriteAsJsonAsync(new
                {
                    status = report.Status.ToString(),
                    service = Tracing.ServiceName,
                    version,
                    environment = environment.EnvironmentName,
                    os = RuntimeInformation.OSDescription,
                    host = Environment.MachineName, // the container ID when running in Docker
                    // Azure Container Apps sets these in every container (null elsewhere). They show which
                    // revision and replica answered, which makes a traffic split (blue-green / canary) visible.
                    revision = Environment.GetEnvironmentVariable("CONTAINER_APP_REVISION"),
                    replica = Environment.GetEnvironmentVariable("CONTAINER_APP_REPLICA_NAME"),
                    checks = report.Entries.ToDictionary(
                        entry => entry.Key,
                        entry => new
                        {
                            status = entry.Value.Status.ToString(),
                            durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                            error = entry.Value.Exception?.Message
                        })
                });
            }
        }).AllowAnonymous();

        return app;
    }
}
