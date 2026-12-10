using Microsoft.AspNetCore.Authorization;
using QuotesApi.Infrastructure;

namespace QuotesApi.Auth;

// Succeeds when the caller created the quote in the route ({id}). It is resolved from DI per
// request (registered scoped), so it can use the repository to load the quote.
public sealed class QuoteOwnerHandler(IQuoteRepository quotes, CallerIdentity callers)
    : AuthorizationHandler<QuoteOwnerRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, QuoteOwnerRequirement requirement)
    {
        // For endpoint authorization the resource is the request's HttpContext.
        if (context.Resource is not HttpContext http
            || !int.TryParse(http.GetRouteValue("id")?.ToString(), out var quoteId))
            return;

        var quote = await quotes.GetByIdAsync(quoteId, http.RequestAborted);

        // Nothing to protect: let the endpoint answer 404 (or 400 for an invalid id).
        // Quotes are publicly readable, so this reveals nothing GET doesn't.
        if (quote is null)
        {
            context.Succeed(requirement);
            return;
        }

        if (quote.IsOwnedBy(callers.GetOwnerId(context.User)))
            context.Succeed(requirement);
        // Otherwise do nothing: another handler (moderator) may still succeed. If none does, 403.
    }
}
