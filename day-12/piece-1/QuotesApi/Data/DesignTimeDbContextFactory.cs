
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QuotesApi.Data;

public sealed class DesignTimeDbContextFactory
    : IDesignTimeDbContextFactory<QuotesDbContext>
{
    public QuotesDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable(
                "ConnectionStrings__DefaultConnection")
            ?? throw new InvalidOperationException(
                "Database connection string is missing.");

        var options = new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new QuotesDbContext(options);
    }
}
