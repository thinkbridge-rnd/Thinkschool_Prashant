using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Infrastructure;

namespace QuotesApi.ContractTests;

/// <summary>
/// Boots the real Week-1 API (day-5/piece-6/QuotesApi) in memory, on a new database that is dropped
/// afterwards. The "Testing" environment loads no user secrets, so it never contacts Key Vault, Entra ID
/// or Application Insights.
/// </summary>
public sealed class Week1Api : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Email = "reader@example.com";
    public const string Password = "Contract-Test-Only-1";

    // Another local server: $env:CONTRACT_SQLSERVER = '(localdb)\MSSQLLocalDB'
    private static readonly string SqlServer =
        Environment.GetEnvironmentVariable("CONTRACT_SQLSERVER") ?? @"localhost\SQLEXPRESS";

    private readonly string _database = $"QuotesContract_{Guid.NewGuid():N}";

    /// <summary>The 201 from creating quote #1, kept because creating it again would change the list.</summary>
    public HttpResponseMessage CreatedResponse { get; private set; } = null!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes",
            $"Server={SqlServer};Database={_database};Trusted_Connection=True;TrustServerCertificate=True");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("EntraId:TenantId", "");
        builder.UseSetting("EntraId:ClientId", "");
        // The default in Development, which is how the API runs next to `ng serve`.
        builder.ConfigureServices(services =>
            services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true));
    }

    public async Task InitializeAsync()
    {
        using (var scope = Services.CreateScope()) // first use of Services starts the app and runs its migrations
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await DevelopmentUserSeeder.SeedAsync(users, Email, Password, CancellationToken.None);
        }

        using var client = await SignedInClientAsync();
        CreatedResponse = await client.PostAsJsonAsync("/api/quotes",
            new { author = "Seneca", text = "Begin at once to live." });
        await client.PostAsJsonAsync("/api/quotes", new { author = "Ada Lovelace", text = "The more I study, the more insatiable I feel." });
        await client.PostAsJsonAsync("/api/quotes", new { author = "Grace Hopper", text = "We have always done it this way." });
    }

    public async Task<JsonElement> LoginAsync()
    {
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = Email, password = Password });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<HttpClient> SignedInClientAsync()
    {
        var login = await LoginAsync();
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login.GetProperty("access_token").GetString());
        return client;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<QuotesDbContext>().Database.EnsureDeletedAsync();
        await DisposeAsync();
    }
}
