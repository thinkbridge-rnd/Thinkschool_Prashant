using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ChangeTracking.Demo;

/// <summary>
/// Builds the DbContext options and seeds the data set.
/// Provider: SQLite file by default (no setup). Set DAY10_PROVIDER=sqlserver to use SQL Server
/// (connection string from DAY10_SQLSERVER, default: local SQLEXPRESS, Windows auth).
/// Environment variables are used, not CLI args, because BenchmarkDotNet runs each benchmark
/// in a child process that inherits the environment but not our arguments.
/// </summary>
public static class Database
{
    public const int CustomerCount = 100;
    public const int OrderCount = 10_000;

    public static string Provider =>
        string.Equals(Environment.GetEnvironmentVariable("DAY10_PROVIDER"), "sqlserver", StringComparison.OrdinalIgnoreCase)
            ? "sqlserver"
            : "sqlite";

    public static string ConnectionString => Provider == "sqlserver"
        ? Environment.GetEnvironmentVariable("DAY10_SQLSERVER")
          ?? @"Server=localhost\SQLEXPRESS;Database=ChangeTrackerDay10;Trusted_Connection=True;TrustServerCertificate=True"
        : $"Data Source={Path.Combine(Path.GetTempPath(), "changetracker-day10.db")}";

    public static DbContextOptions<ShopContext> Options(params IInterceptor[] interceptors)
    {
        var b = new DbContextOptionsBuilder<ShopContext>();
        if (Provider == "sqlserver") b.UseSqlServer(ConnectionString);
        else b.UseSqlite(ConnectionString);
        if (interceptors.Length > 0) b.AddInterceptors(interceptors);
        return b.Options;
    }

    /// <summary>Drops and recreates the schema, then inserts 100 customers and 10,000 orders (deterministic).</summary>
    public static void Reset(DbContextOptions<ShopContext> options)
    {
        using var db = new ShopContext(options);
        db.Database.EnsureDeleted();
        db.Database.EnsureCreated();
        Seed(db);
    }

    public static void Seed(ShopContext db)
    {
        var rng = new Random(42);
        string[] statuses = ["Placed", "Paid", "Shipped", "Delivered", "Cancelled"];
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var customers = Enumerable.Range(1, CustomerCount)
            .Select(i => new Customer { Name = $"Customer {i:000}", Email = $"customer{i:000}@example.test" })
            .ToList();

        for (var i = 0; i < OrderCount; i++)
        {
            customers[i % CustomerCount].Orders.Add(new Order
            {
                PlacedAt = start.AddMinutes(i * 37),
                Total = Math.Round((decimal)(rng.NextDouble() * 500 + 5), 2),
                Status = statuses[rng.Next(statuses.Length)],
                ShippingAddress = $"{rng.Next(1, 999)} Example Street, Pune {411000 + rng.Next(1, 60)}",
            });
        }

        db.Customers.AddRange(customers);
        db.SaveChanges();
        db.ChangeTracker.Clear(); // seeding context must not leak tracked entities into the demos
    }
}

/// <summary>Counts SQL commands sent to the database, so the demo can prove when a call hits the DB and when it doesn't.</summary>
public sealed class CommandCounter : DbCommandInterceptor
{
    public int Count { get; private set; }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Count++;
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Count++;
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Count++;
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Count++;
        return ValueTask.FromResult(result);
    }
}
