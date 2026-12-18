using System.Diagnostics;
using Azure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Serilog;
using Serilog.Context;

const string UserIdItem = "UserId"; // HttpContext.Items key, read by the request-summary log line

var builder = WebApplication.CreateBuilder(args);

// Configuration sources, lowest to highest precedence (a later source overrides an earlier one):
//   1. appsettings.json                 defaults, committed, no secrets
//   2. appsettings.{Environment}.json   per-environment overrides (Development, Production), no secrets
//   3. user secrets                     Development only: local secrets, outside the repository
//   4. Azure Key Vault                  only when KeyVault:Uri is set (below)
//   5. environment variables            highest: Jwt__SigningKey overrides Jwt:SigningKey from everywhere else
//   6. command-line arguments
// WebApplication.CreateBuilder sets up 1, 2, 3, 5 and 6.

// Optional Key Vault provider (Day 4 Piece 6). Every secret becomes a configuration key, with "--" read
// as ":", so the secret AzureMonitor--ConnectionString becomes AzureMonitor:ConnectionString.
// DefaultAzureCredential: managed identity in Azure, `az login` / Visual Studio sign-in on a dev machine.
// Read before the container exists, so it is bound with Get<T>() instead of IOptions<T>.
var keyVault = builder.Configuration.GetSection(KeyVaultOptions.SectionName).Get<KeyVaultOptions>();
if (!string.IsNullOrWhiteSpace(keyVault?.Uri))
{
    builder.Configuration.AddAzureKeyVault(new Uri(keyVault.Uri), new DefaultAzureCredential());

    // A source added now goes on top, above the environment variables. Adding environment variables and
    // command-line arguments again puts them back on top, so an environment variable always wins.
    builder.Configuration.AddEnvironmentVariables();
    builder.Configuration.AddCommandLine(args);
}

// Secrets never go in appsettings*.json: stop at startup if one is found there.
ConfigurationSecretsGuard.EnsureNoSecretsInAppSettings(builder.Configuration);

// Read before the container exists: it decides whether the Azure Monitor exporter is registered at all.
// AzureMonitor:ConnectionString (Key Vault) or, Day 5 Piece 5, the standard APPLICATIONINSIGHTS_CONNECTION_STRING.
var azureMonitorConnectionString = Telemetry.GetConnectionString(builder.Configuration);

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
builder.Services.AddApiHealthChecks(); // GET /health: app + SQL Server reachable (Day 5 Piece 2)
builder.Services.AddOptions<SeedUserOptions>().Bind(builder.Configuration.GetSection(SeedUserOptions.SectionName));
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
        "Application Insights is off: neither {Key} nor {EnvVar} is set",
        Telemetry.ConnectionStringKey, Telemetry.StandardConnectionStringVariable);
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
app.MapAuthorEndpoints(); // Day 11: slow (N+1) and fast versions of "authors with their latest quotes"
app.MapHealthEndpoint();

// Apply pending EF Core migrations before accepting requests.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();

    // Development-only test account from User Secrets ("SeedUser" section, typed: SeedUserOptions).
    var seed = scope.ServiceProvider.GetRequiredService<IOptions<SeedUserOptions>>().Value;

    if (app.Environment.IsDevelopment() && seed.IsConfigured)
    {
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();

        await DevelopmentUserSeeder.SeedAsync(
            users,
            seed.Email,
            seed.Password,
            CancellationToken.None);
    }
}

app.Run();

// Exposes Program to WebApplicationFactory in tests.
public partial class Program { }
