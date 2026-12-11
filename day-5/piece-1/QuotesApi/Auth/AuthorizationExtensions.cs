using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Auth;

public static class AuthorizationExtensions
{
    /// <summary>Policies and handlers. Controllers opt in with [Authorize(Policy = ...)] or [AllowAnonymous].</summary>
    public static IServiceCollection AddApiAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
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

        // Scoped: the owner handler loads the quote through the per-request repository.
        services.AddScoped<IAuthorizationHandler, QuoteOwnerHandler>();
        services.AddScoped<IAuthorizationHandler, QuoteModeratorHandler>();
        return services;
    }
}
