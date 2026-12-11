using Microsoft.EntityFrameworkCore;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Quotes")
            ?? throw new InvalidOperationException(
                "Connection string 'Quotes' was not found.");

        // SQL Server. No EnableRetryOnFailure: RefreshTokenService opens its own transaction,
        // which a retrying execution strategy does not allow.
        services.AddDbContext<QuotesDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        return services;
    }
}
