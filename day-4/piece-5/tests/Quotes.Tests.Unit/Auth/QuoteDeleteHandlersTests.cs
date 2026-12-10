using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using QuotesApi.Auth;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// The two handlers behind the "can-delete-quote" policy. The HTTP paths (owner 204, other user 403,
/// moderator 204) are covered end to end in the integration tests; these pin the edge cases that
/// cannot be reached over HTTP today, where the safe answer is "deny".
/// </summary>
public sealed class QuoteDeleteHandlersTests
{
    private readonly IQuoteRepository _quotes = Substitute.For<IQuoteRepository>();
    private readonly CallerIdentity _callers = new(TestConfig.Jwt());

    [Fact]
    public async Task OwnerHandler_ResourceIsNotAnHttpContext_DoesNotSucceed()
    {
        // e.g. someone later calls IAuthorizationService with the policy outside an endpoint
        var context = await RunOwnerHandler(LocalUser("7"), resource: null);

        context.HasSucceeded.Should().BeFalse();
        await _quotes.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Theory]
    [InlineData(null)]      // policy put on a route without {id}
    [InlineData("abc")]     // route without the :int constraint
    public async Task OwnerHandler_RouteHasNoIntegerId_DoesNotSucceed(string? id)
    {
        var context = await RunOwnerHandler(LocalUser("7"), Http(id));

        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task OwnerHandler_CallerOwnsTheQuote_Succeeds()
    {
        _quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(QuoteOwnedBy("local:7"));

        var context = await RunOwnerHandler(LocalUser("7"), Http("5"));

        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task OwnerHandler_SomeoneElsesQuote_DoesNotSucceed()
    {
        _quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(QuoteOwnedBy("local:8"));

        var context = await RunOwnerHandler(LocalUser("7"), Http("5"));

        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task ModeratorHandler_AdminRole_Succeeds()
    {
        var context = await RunModeratorHandler(LocalUser("7", ("roles", Roles.QuotesAdmin)));

        context.HasSucceeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("roles", "Quotes.Reader")]
    [InlineData("role", "Quotes.Admin")]       // right value, wrong claim type
    [InlineData("scope", "Quotes.Admin")]
    public async Task ModeratorHandler_NoAdminRoleClaim_DoesNotSucceed(string type, string value)
    {
        var context = await RunModeratorHandler(LocalUser("7", (type, value)));

        context.HasSucceeded.Should().BeFalse();
    }

    private async Task<AuthorizationHandlerContext> RunOwnerHandler(ClaimsPrincipal user, object? resource)
    {
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, resource);
        await new QuoteOwnerHandler(_quotes, _callers).HandleAsync(context);
        return context;
    }

    private static async Task<AuthorizationHandlerContext> RunModeratorHandler(ClaimsPrincipal user)
    {
        var context = new AuthorizationHandlerContext([new QuoteOwnerRequirement()], user, Http("5"));
        await new QuoteModeratorHandler().HandleAsync(context);
        return context;
    }

    private static HttpContext Http(string? routeId)
    {
        var http = new DefaultHttpContext();
        if (routeId is not null)
            http.Request.RouteValues["id"] = routeId;
        return http;
    }

    private static ClaimsPrincipal LocalUser(string sub, params (string Type, string Value)[] extra) =>
        new(new ClaimsIdentity(
            new[] { new Claim("iss", TestConfig.Issuer), new Claim("sub", sub) }
                .Concat(extra.Select(c => new Claim(c.Type, c.Value))),
            authenticationType: "Bearer"));

    private static Quote QuoteOwnedBy(string ownerId) => Quote.Create("Author", "Text", ownerId).Value!;
}
