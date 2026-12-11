using Microsoft.EntityFrameworkCore;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using Serilog;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Telemetry;

var builder = WebApplication.CreateBuilder(args);

// Serilog replaces the default logger.
// Levels and console format come from appsettings.json.
// FromLogContext adds the per-request TraceId to log entries.
// preserveStaticLogger: each host owns its logger instead of setting the process-wide Log.Logger,
// so a host shutting down (CloseAndFlush) cannot silence another one, e.g. between integration tests.
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext(),
    preserveStaticLogger: true);

// OpenTelemetry tracing: request, EF Core and HttpClient spans, exported over OTLP (Telemetry/).
builder.Services.AddTracing();

builder.Services.AddDataAccess(builder.Configuration);       // Data/ + Repositories/
builder.Services.AddApplicationServices();                  // Services/
builder.Services.AddApiAuthentication(builder.Configuration); // Auth/
builder.Services.AddApiAuthorization();                     // Auth/: policies + handlers

// MVC controllers (Controllers/). [ApiController] gives attribute routing, automatic 400s for
// malformed requests and problem+json error bodies.
builder.Services.AddControllers();
builder.Services.AddSwaggerWithJwt();                       // Extensions/

var app = builder.Build();

// Every log entry of a request carries its OpenTelemetry TraceId (Middleware/).
app.UseMiddleware<TraceIdLoggingMiddleware>();

// The summary line goes to this host's logger (not the unused static one).
app.UseSerilogRequestLogging(options => options.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

// Exception handling
app.UseMiddleware<ExceptionMiddleware>();

// Swagger documentation
app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
app.UseAuthorization();

// API endpoints: every controller in Controllers/.
app.MapControllers();

// Apply pending EF Core migrations before accepting requests.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();

    // Development-only test account from User Secrets.
    var seedEmail = app.Configuration["SeedUser:Email"];
    var seedPassword = app.Configuration["SeedUser:Password"];

    if (app.Environment.IsDevelopment()
        && !string.IsNullOrWhiteSpace(seedEmail)
        && !string.IsNullOrEmpty(seedPassword))
    {
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();

        await DevelopmentUserSeeder.SeedAsync(
            users,
            seedEmail,
            seedPassword,
            CancellationToken.None);
    }

    // Development-only demo quotes, so the Day 5 N+1 is visible in a trace (DemoData section).
    if (app.Environment.IsDevelopment())
    {
        var demo = app.Configuration.GetSection(DemoDataOptions.SectionName).Get<DemoDataOptions>() ?? new();
        var added = await DemoDataSeeder.SeedAsync(db, demo, CancellationToken.None);
        if (added > 0)
            app.Logger.LogInformation("Seeded {Count} demo quotes", added);
    }
}

app.Run();

// Exposes Program to WebApplicationFactory in tests.
public partial class Program { }
