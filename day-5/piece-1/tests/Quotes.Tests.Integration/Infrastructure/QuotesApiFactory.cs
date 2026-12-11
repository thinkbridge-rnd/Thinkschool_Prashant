using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenTelemetry;
using OpenTelemetry.Trace;
using QuotesApi.Auth;
using QuotesApi.DTOs;
using QuotesApi.Models;
using QuotesApi.Data;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration.Infrastructure;

/// <summary>
/// Boots the real API in memory against the Testcontainers SQL Server. Each factory points the
/// app at its own new database on the container (connection string from the container), and the
/// app's startup code applies the EF migrations to it. IClock is swapped for a FakeClock;
/// everything else is production code.
/// </summary>
public sealed class QuotesApiFactory(SqlServerFixture sqlServer) : WebApplicationFactory<Program>
{
    public const string UserEmail = "user@example.com";
    public const string OtherUserEmail = "other@example.com";

    /// <summary>Listed in Jwt:AdminEmails, so this user's tokens carry the Quotes.Admin (moderator) role.</summary>
    public const string ModeratorEmail = "moderator@example.com";
    public const string Password = "Correct-Horse-Battery-Staple-1";

    /// <summary>This test's own database on the container.</summary>
    public string ConnectionString { get; } = sqlServer.NewDatabaseConnectionString();

    public FakeClock Clock { get; } = new();

    /// <summary>Every log event the app wrote, with its properties (TraceId, QuoteId, ...).</summary>
    public InMemoryLogSink Logs { get; } = new();

    /// <summary>Every span the app finished (request, EF Core queries, our own spans).</summary>
    public InMemorySpanExporter Traces { get; } = new();

    /// <summary>The app's HS256 key, so a test can sign a token the API did not issue itself.</summary>
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing": no User Secrets, no development seeding.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes", ConnectionString); // the container, not LocalDB
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Jwt:AdminEmails:0", ModeratorEmail);
        builder.UseSetting("EntraId:TenantId", "");  // local JWT only, whatever appsettings says
        builder.UseSetting("EntraId:ClientId", "");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
            services.AddSingleton<Serilog.Core.ILogEventSink>(Logs);
            // Next to the app's own OTLP exporter: same tracer provider, spans also land in memory.
            services.ConfigureOpenTelemetryTracerProvider(tracing =>
                tracing.AddProcessor(new SimpleActivityExportProcessor(Traces)));
        });
    }

    /// <summary>A client carrying the given bearer token.</summary>
    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>Creates the user through the app's own seeding/BCrypt code.</summary>
    public async Task SeedUserAsync(string email = UserEmail)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        await DevelopmentUserSeeder.SeedAsync(users, email, Password, CancellationToken.None);
    }

    /// <summary>Seeds the user and signs in through POST /api/auth/login.</summary>
    public async Task<LoginResponse> LoginAsync(string email = UserEmail)
    {
        await SeedUserAsync(email);
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    /// <summary>Runs a query against this test's database, for arranging or asserting state.</summary>
    public async Task<T> QueryDbAsync<T>(Func<QuotesDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<QuotesDbContext>());
    }
}
