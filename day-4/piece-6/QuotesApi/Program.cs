using System.Diagnostics;
using Azure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Serilog;
using Serilog.Context;

const string UserIdItem = "UserId"; // HttpContext.Items key, read by the request-summary log line

var builder = WebApplication.CreateBuilder(args);

// Secrets from Azure Key Vault (Day 4 Piece 6). Every secret becomes a configuration key, with "--"
// read as ":"; the secret AzureMonitor--ConnectionString becomes AzureMonitor:ConnectionString.
// DefaultAzureCredential: managed identity in Azure, `az login` / Visual Studio sign-in on a dev machine.
// The vault URI is not a secret; it comes from KeyVault:Uri (user secrets, app setting or env var KeyVault__Uri).
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());

var azureMonitorConnectionString = builder.Configuration[Telemetry.ConnectionStringKey];

// Serilog replaces the default logger.
// Levels and console format come from appsettings.json.
// FromLogContext adds the per-request TraceId and UserId to log entries.
// preserveStaticLogger: each host owns its logger instead of setting the process-wide Log.Logger,
// so a host shutting down (CloseAndFlush) cannot silence another one, e.g. between integration tests.
// writeToProviders: Serilog also hands every event to the registered ILoggerProviders, which is how
// the OpenTelemetry log provider (and so Application Insights) receives logs. The default providers
// are cleared first, or the built-in console logger would print every line a second time.
builder.Logging.ClearProviders();
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext(),
    preserveStaticLogger: true,
    writeToProviders: true);

// OpenTelemetry: traces over OTLP (Jaeger / Aspire); traces + metrics + logs to Application Insights
// when the connection string was found (Key Vault).
builder.Services.AddTelemetry(azureMonitorConnectionString);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiAuthentication(builder.Configuration);

// Authorization policies
builder.Services.AddAuthorization(options =>
{
    // Deny by default: endpoints require an authenticated user
    // unless explicitly marked AllowAnonymous.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy(Policies.CanEditQuotes, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(Scopes.ClaimType, Scopes.QuotesWrite));

    options.AddPolicy(Policies.CanDeleteQuote, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(Scopes.ClaimType, Scopes.QuotesWrite)
        .AddRequirements(new QuoteOwnerRequirement()));
});

// Swagger configuration
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "QuotesApi",
        Version = "v1"
    });

    // JWT Bearer authentication definition
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT access token."
    });

    // Apply Bearer authentication to Swagger API operations
    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});

// Authorization handlers
builder.Services.AddScoped<IAuthorizationHandler, QuoteOwnerHandler>();
builder.Services.AddScoped<IAuthorizationHandler, QuoteModeratorHandler>();

var app = builder.Build();

// Say once, at startup, where telemetry goes: a missing connection string should not go unnoticed.
if (string.IsNullOrWhiteSpace(azureMonitorConnectionString))
    app.Logger.LogWarning(
        "Application Insights is off: no {Key} (set KeyVault:Uri to a vault holding the secret AzureMonitor--ConnectionString)",
        Telemetry.ConnectionStringKey);
else
    app.Logger.LogInformation("Application Insights is on: traces, metrics and logs are exported to Azure Monitor");

// Correlation ID: every log entry during a request carries the same TraceId,
// the OpenTelemetry trace ID of the request's span, so logs and traces link up.
app.Use((context, next) =>
{
    var traceId = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;
    using (LogContext.PushProperty("TraceId", traceId))
        return next(context);
});

// The summary line goes to this host's logger (not the unused static one).
// It is written after the request finished, outside the UserId scope below, so UserId is added here too.
app.UseSerilogRequestLogging(options =>
{
    options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
    options.EnrichDiagnosticContext = (diagnostics, context) =>
    {
        if (context.Items[UserIdItem] is string userId)
            diagnostics.Set("UserId", userId);
    };
});

// Exception handling
app.UseMiddleware<ExceptionMiddleware>();

// Swagger documentation
app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();

// UserId: once the caller is known, every log entry of the request carries it (App Insights:
// customDimensions.UserId), and the request span gets enduser.id (App Insights: user_AuthenticatedId).
// The value is the same stable owner ID the API stores ("local:7", "entra:<oid>"), not an email.
app.Use(async (context, next) =>
{
    var userId = context.RequestServices.GetRequiredService<CallerIdentity>().GetOwnerId(context.User);
    if (userId is null)
    {
        await next(context);
        return;
    }

    context.Items[UserIdItem] = userId;
    Activity.Current?.SetTag("enduser.id", userId);
    using (LogContext.PushProperty("UserId", userId))
        await next(context);
});

app.UseAuthorization();

// API endpoints
app.MapAuthEndpoints();
app.MapQuoteEndpoints();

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
}

app.Run();

// Exposes Program to WebApplicationFactory in tests.
public partial class Program { }
