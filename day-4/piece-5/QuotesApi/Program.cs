using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using QuotesApi.Auth;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using QuotesApi.Middleware;
using Serilog;
using Serilog.Context;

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

// OpenTelemetry tracing: request, EF Core and HttpClient spans, exported over OTLP.
builder.Services.AddTracing();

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

// Correlation ID: every log entry during a request carries the same TraceId,
// the OpenTelemetry trace ID of the request's span, so logs and traces link up.
app.Use((context, next) =>
{
    var traceId = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;
    using (LogContext.PushProperty("TraceId", traceId))
        return next(context);
});

// The summary line goes to this host's logger (not the unused static one).
app.UseSerilogRequestLogging(options => options.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

// Exception handling
app.UseMiddleware<ExceptionMiddleware>();

// Swagger documentation
app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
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
