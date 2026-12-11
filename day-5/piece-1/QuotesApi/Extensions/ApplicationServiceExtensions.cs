using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class ApplicationServiceExtensions
{
    /// <summary>Business logic (Services/). Scoped: they use the per-request repositories.</summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IQuoteService, QuoteService>();
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }
}
