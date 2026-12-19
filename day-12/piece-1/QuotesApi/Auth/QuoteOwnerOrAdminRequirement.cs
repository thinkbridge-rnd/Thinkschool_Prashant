using Microsoft.AspNetCore.Authorization;
using QuotesApi.Extensions;
using QuotesApi.Models;

namespace QuotesApi.Auth;

/// <summary>Marker: "the caller owns the quote, or is an admin". It carries no data itself.</summary>
public sealed class QuoteOwnerOrAdminRequirement : IAuthorizationRequirement;

/// <summary>
/// The rule lives here. It is resource-based: the second generic argument (Quote) is the
/// object being protected, so the handler can compare quote.OwnerId with the caller.
/// Handlers are resolved from DI, so a real-world version could inject a service
/// (e.g. a team-membership lookup) through the constructor.
/// </summary>
public sealed class QuoteOwnerOrAdminHandler
    : AuthorizationHandler<QuoteOwnerOrAdminRequirement, Quote>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        QuoteOwnerOrAdminRequirement requirement,
        Quote quote)
    {
        if (context.User.HasClaim(Permissions.ClaimType, Permissions.QuotesAdmin))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var userId = context.User.GetUserId();
        if (userId is not null
            && quote.OwnerId is not null
            && string.Equals(quote.OwnerId, userId, StringComparison.OrdinalIgnoreCase))
        {
            context.Succeed(requirement);
        }

        // Not calling Succeed (and not Fail) = "this handler has no opinion" -> denied
        // unless another handler for the same requirement succeeds.
        return Task.CompletedTask;
    }
}
