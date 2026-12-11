using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Auth;

/// <summary>
/// Succeeds for moderators (role Quotes.Admin): they may delete any quote, including quotes
/// created before ownership was recorded (OwnerId null), which no one owns.
/// </summary>
public sealed class QuoteModeratorHandler : AuthorizationHandler<QuoteOwnerRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, QuoteOwnerRequirement requirement)
    {
        if (context.User.HasClaim(Roles.ClaimType, Roles.QuotesAdmin))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
