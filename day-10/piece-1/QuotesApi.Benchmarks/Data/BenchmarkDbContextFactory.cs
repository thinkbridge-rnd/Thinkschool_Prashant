using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;

namespace QuotesApi.Benchmarks.Data;

// Creates a QuotesDbContext pointing at the same database the API uses.
public static class BenchmarkDbContextFactory
{
    // Change this if your SQL Server is not localhost\SQLEXPRESS,
    // or set the QUOTES_DB environment variable.
    private const string DefaultConnectionString =
        @"Server=localhost\SQLEXPRESS;Database=QuotesDay10;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=60;Command Timeout=120";

    public static QuotesDbContext Create()
    {
        var connectionString = Environment.GetEnvironmentVariable("QUOTES_DB") ?? DefaultConnectionString;

        var options = new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new QuotesDbContext(options);
    }
}
