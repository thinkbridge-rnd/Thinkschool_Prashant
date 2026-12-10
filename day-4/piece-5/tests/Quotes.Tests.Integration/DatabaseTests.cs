using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration;

/// <summary>The test database itself: real SQL Server from the container, migrated at startup, private to each test.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class DatabaseTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task Startup_FreshDatabase_AppliesEveryEfMigration()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);

        // Act: CreateClient boots the app, whose startup runs Database.MigrateAsync()
        using var client = api.CreateClient();

        // Assert
        var (all, applied, pending) = await api.QueryDbAsync(async db => (
            db.Database.GetMigrations().ToList(),
            (await db.Database.GetAppliedMigrationsAsync()).ToList(),
            (await db.Database.GetPendingMigrationsAsync()).ToList()));
        all.Should().NotBeEmpty();
        applied.Should().Equal(all);
        pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_FreshDatabase_CreatesEveryTable()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        using var client = api.CreateClient();

        // Act
        var tables = await api.QueryDbAsync(db => db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME AS Value FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync());

        // Assert
        tables.Should().Contain(["Quotes", "Users", "RefreshTokens", "__EFMigrationsHistory"]);
    }

    [Fact]
    public async Task Database_UnderTest_IsSqlServer2022FromTheContainer()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);

        // Act
        var (provider, dataSource, version) = await api.QueryDbAsync(async db => (
            db.Database.ProviderName,
            new SqlConnectionStringBuilder(db.Database.GetConnectionString()).DataSource,
            await db.Database.SqlQueryRaw<string>("SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)) AS Value").SingleAsync()));

        // Assert
        provider.Should().Be("Microsoft.EntityFrameworkCore.SqlServer");
        dataSource.Should().Be(new SqlConnectionStringBuilder(sqlServer.ServerConnectionString).DataSource);
        version.Should().StartWith("16."); // SQL Server 2022
    }

    [Fact]
    public async Task TwoTests_EachWithItsOwnDatabase_DoNotSeeEachOthersData()
    {
        // Arrange: "test A" writes a quote into its own database
        await using var first = new QuotesApiFactory(sqlServer);
        var login = await first.LoginAsync();
        using var firstClient = first.CreateClient(login.AccessToken);
        (await firstClient.PostAsJsonAsync("/api/quotes", new CreateQuoteRequest("Seneca", "Mine only.")))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // Act: "test B" gets its own database on the same container
        await using var second = new QuotesApiFactory(sqlServer);
        using var secondClient = second.CreateClient();
        var page = await secondClient.GetFromJsonAsync<PagedQuotesResponse>("/api/quotes");

        // Assert
        second.ConnectionString.Should().NotBe(first.ConnectionString);
        page!.TotalCount.Should().Be(0);
        (await first.QueryDbAsync(db => db.Quotes.CountAsync())).Should().Be(1);
    }
}
