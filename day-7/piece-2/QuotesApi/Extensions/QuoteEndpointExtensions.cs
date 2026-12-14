using System.Security.Claims;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class QuoteEndpointExtensions
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/quotes").WithTags("Quotes");

        group.MapGet("", async (
            int? page,
            int? size,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            var currentPage = page ?? 1;
            var pageSize = size ?? 10;
            var errors = new Dictionary<string, string[]>();
            if (currentPage < 1)
                errors["page"] = ["Page must be greater than or equal to 1."];
            if (pageSize < 1 || pageSize > 100)
                errors["size"] = ["Size must be between 1 and 100."];
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var result = await repository.GetPageAsync(
                currentPage, pageSize, cancellationToken);
            var items = result.Items
                .Select(q => new QuoteResponse(q.Id, q.Author.Name, q.Text))
                .ToArray();
            var totalPages = (int)Math.Ceiling(result.TotalCount / (double)pageSize);

            return Results.Ok(new PagedQuotesResponse(
                currentPage, pageSize, result.TotalCount, totalPages, items));
        })
        .AllowAnonymous() // quotes are public to read
        .WithName("GetQuotes")
        .Produces<PagedQuotesResponse>()
        .ProducesValidationProblem();

        group.MapPost("", async (
            CreateQuoteRequest request,
            ClaimsPrincipal user,
            CallerIdentity callers,
            IQuoteRepository repository,
            IClock clock,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            // A token with quotes.write but no user identity (e.g. an Entra app-only token) can't own a quote.
            var ownerId = callers.GetOwnerId(user);
            if (ownerId is null)
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Quotes can only be created on behalf of a user.");

            var result = Quote.Create(request.Author, request.Text, ownerId, clock.UtcNow);
            if (!result.IsSuccess)
                return Results.ValidationProblem(result.Errors
                    .GroupBy(e => e.Field)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));

            var created = await repository.AddAsync(result.Value!, cancellationToken);
            var response = new QuoteResponse(created.Id, created.Author.Name, created.Text);
            loggerFactory.CreateLogger("QuotesApi.Endpoints.Quotes")
                .LogInformation("Created quote {QuoteId} for user {UserId}", created.Id, ownerId);

            return Results.Created($"/api/quotes/{created.Id}", response);
        })
        .RequireAuthorization(Policies.CanEditQuotes)
        .WithName("CreateQuote")
        .Produces<QuoteResponse>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden)
        .ProducesValidationProblem();

        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            if (id <= 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["id"] = ["ID must be greater than zero."]
                });

            var quote = await repository.GetByIdAsync(id, cancellationToken);
            return quote is null
                ? (IResult)Results.NotFound()
                : Results.Ok(new QuoteResponse(quote.Id, quote.Author.Name, quote.Text));
        })
        .AllowAnonymous()
        .WithName("GetQuoteById")
        .Produces<QuoteResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem();

        group.MapDelete("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            if (id <= 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["id"] = ["ID must be greater than zero."]
                });

            var deleted = await repository.DeleteAsync(id, cancellationToken);
            return deleted ? (IResult)Results.NoContent() : Results.NotFound();
        })
        // quotes.write AND (owner OR moderator): see Program.cs and QuoteOwnerRequirement.
        .RequireAuthorization(Policies.CanDeleteQuote)
        .WithName("DeleteQuote")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem();

        return endpoints;
    }
}
