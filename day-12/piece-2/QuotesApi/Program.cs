using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using Serilog;
using Serilog.Context;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Telemetry;
using System.Diagnostics;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;

// NEW: MediatR and Commands
using MediatR;
using QuotesApi.Commands;

// Minimal console logger that only lives until the real one (below) is configured, so that
// startup failures such as a missing JWT key are still logged.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args); //1 init. the app

    // Key Vault FIRST, so every later read of builder.Configuration (the App Insights connection string
    // below) can see its secrets. Only the vault ADDRESS lives in config; there is no password:
    // DefaultAzureCredential uses your `az login` locally and the app's managed identity in Azure.
    // A secret named "ApplicationInsights--ConnectionString" becomes "ApplicationInsights:ConnectionString".
    // If KeyVault:Uri is set but unreachable, startup fails loudly on purpose (fail fast, not silent).
    var keyVaultUri = builder.Configuration["KeyVault:Uri"];
    if (!string.IsNullOrWhiteSpace(keyVaultUri))
    {
        builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());
    }

    // Azure Monitor is switched on only when a connection string exists (from Key Vault, or an environment
    // variable for a one-off test). With none, the app runs exactly as before: local logs + OTLP/Jaeger.
    // (APPLICATIONINSIGHTS_CONNECTION_STRING is the standard name Azure App Service injects.)
    var appInsightsConnectionString = builder.Configuration["ApplicationInsights:ConnectionString"];
    if (string.IsNullOrWhiteSpace(appInsightsConnectionString))
    {
        appInsightsConnectionString = builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
    }
    var useAzureMonitor = !string.IsNullOrWhiteSpace(appInsightsConnectionString);

    if (useAzureMonitor)
    {
        // Serilog (below) forwards each event to the other logging providers, and that is how the logs reach
        // OpenTelemetry. The default console provider would then print every line twice, so remove it;
        // Serilog's own console sink stays.
        builder.Logging.ClearProviders();
    }

    // Replace the default logger with Serilog. Levels, sinks and the output template all come from
    // the "Serilog" section of appsettings*.json; Enrich.FromLogContext() is what lets the TraceId
    // pushed by the middleware below appear on every log line of a request.
    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext(),
        writeToProviders: useAzureMonitor);

    // OpenTelemetry: every request becomes a trace; each EF query, outbound HTTP call and our own
    // custom span (AppTelemetry.Source) becomes a child span inside it.
    var openTelemetry = builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(AppTelemetry.ServiceName));

    if (useAzureMonitor)
    {
        // One call exports traces, metrics AND logs to Application Insights. It also turns on the ASP.NET
        // Core, HttpClient and SQL instrumentation, so they are not added a second time below.
        openTelemetry.UseAzureMonitor(options =>
        {
            options.ConnectionString = appInsightsConnectionString;

            // Keep EVERY trace (the default keeps only ~5 per second). Fine at this app's size; for a busy
            // production API, raise cost control by setting TracesPerSecond or SamplingRatio instead.
            options.TracesPerSecond = null;

            // Found by testing against a fake ingestion endpoint: with this left on (the default), every log
            // written during a request (e.g. "User {UserId} logged in") was silently dropped, and only startup
            // logs reached Azure. Turning it off delivers them with the request's operation id and UserId.
            options.EnableTraceBasedLogsSampler = false;
        });
    }

    openTelemetry.WithTracing(tracing =>
    {
        tracing
            .AddSource(AppTelemetry.ServiceName)                // our custom spans
            .AddEntityFrameworkCoreInstrumentation();           // one child span per EF query

        if (!useAzureMonitor)
        {
            tracing
                .AddAspNetCoreInstrumentation()                 // the incoming request = the root span
                .AddHttpClientInstrumentation()                 // outbound calls (e.g. Entra key download)
                .AddOtlpExporter();                             // local Jaeger: OTEL_EXPORTER_OTLP_ENDPOINT, default http://localhost:4317
        }

        // Opt-in: print finished spans to the console (no Jaeger or Docker needed).
        if (builder.Configuration.GetValue<bool>("OpenTelemetry:UseConsoleExporter"))
        {
            tracing.AddConsoleExporter();
        }
    });

    // Local JWT + (optional) Entra ID, routed by a policy scheme
    builder.Services.AddApiAuthentication(builder.Configuration);

    var dbConnection = builder.Configuration.GetConnectionString("DefaultConnection");

    Console.WriteLine(
        $"Database server: {dbConnection?.Split(';').FirstOrDefault()}");

    // Register database and repository services
    builder.Services.AddInfrastructure(builder.Configuration); //2 reg. SQL Server and repo

    // NEW: Register MediatR and discover command/query handlers
    // from the current QuotesApi assembly.
    builder.Services.AddMediatR(cfg =>
        cfg.RegisterServicesFromAssembly(
            typeof(CreateQuoteCommand).Assembly));

    var app = builder.Build(); //3 create app

    // Must be FIRST: puts the request's TraceId on every log line written while the request runs,
    // including the request summary line and anything logged by the exception middleware.
    // The id is the OpenTelemetry trace id (the ASP.NET Core instrumentation has already started the
    // request's Activity by now), so a log line and its trace in Jaeger carry the SAME id.
    app.Use(async (context, next) =>
    {
        var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
        using (LogContext.PushProperty("TraceId", traceId))
        {
            await next();
        }
    });

    // One summary line per request ("HTTP POST /api/quotes responded 200 in 14 ms") instead of
    // the several noisy Microsoft.AspNetCore lines, which are silenced to Warning in appsettings.
    app.UseSerilogRequestLogging();

    // Handle unexpected exceptions
    app.UseMiddleware<ExceptionHandlingMiddleware>(); //4 reg exception handling midd.

    // Bring the database to the latest schema (creates the database itself if it does not exist yet).
    // Fine for development and tests; for a multi-instance production deploy, run migrations as a
    // separate deployment step instead so two instances never migrate at the same time.
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider
            .GetRequiredService<QuotesDbContext>();

        db.Database.Migrate(); //5 apply EF migrations
    }

    app.UseAuthentication(); //both are inbuilt middleware extension methods
    app.UseAuthorization();

    // Register API endpoints
    app.MapQuoteEndpoints(); //6 reg. endpoints
    app.MapAuthEndpoints();

    app.MapGet("/health", () => Results.Ok(new
    {
        status = "Healthy"
    }));

    app.Run();//7 start server
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "The application terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

// Makes the auto-generated Program class visible to the test project (WebApplicationFactory<Program>).
public partial class Program;
