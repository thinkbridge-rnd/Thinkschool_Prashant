using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration.Infrastructure;

public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string Image = "mcr.microsoft.com/mssql/server:2022-latest";

    private readonly MsSqlContainer _container = new MsSqlBuilder(Image).Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>The container's server, as reported by Testcontainers (host + mapped port).</summary>
    public string ServerConnectionString => _container.GetConnectionString();

    /// <summary>
    /// A connection string for a brand-new, uniquely named database on the container. The API's
    /// own startup migration creates it, so every test starts from an empty, fully migrated schema.
    /// </summary>
    public string NewDatabaseConnectionString() =>
        new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"quotes_{Guid.NewGuid():N}"
        }.ConnectionString;
}

/// <summary>Every test class in this collection shares the one container (never a database).</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server container";
}
