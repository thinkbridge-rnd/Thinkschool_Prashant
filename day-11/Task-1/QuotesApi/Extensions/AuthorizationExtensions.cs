using Microsoft.AspNetCore.Authorization;
using QuotesApi.Auth;

namespace QuotesApi.Extensions;

public static class AuthorizationExtensions
{
    public static IServiceCollection AddApiAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            // Claim-based: "may this caller create quotes?"
            options.AddPolicy(Policies.CanWriteQuotes, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(Permissions.ClaimType, Permissions.QuotesWrite));

            // Requirement-based: "may this caller delete THIS quote?"
            // Needs the quote itself, so it is evaluated in the endpoint (resource-based),
            // not by RequireAuthorization on the route.
            options.AddPolicy(Policies.CanDeleteQuote, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(Permissions.ClaimType, Permissions.QuotesWrite)
                .AddRequirements(new QuoteOwnerOrAdminRequirement()));
        });

        // Stateless -> singleton. Use scoped if the handler ever injects a DbContext.
        services.AddSingleton<IAuthorizationHandler, QuoteOwnerOrAdminHandler>();

        // Readable JSON body on 403 for route-level policies (can-write-quotes).
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ForbiddenResultHandler>();
        return services;
    }
}
