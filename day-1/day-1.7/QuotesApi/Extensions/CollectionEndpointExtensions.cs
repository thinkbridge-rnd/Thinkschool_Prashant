using QuotesApi.Contracts;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

/// <summary>
/// Collection endpoints. They never touch the items list directly: every change goes through
/// the aggregate root (new Collection(...), collection.AddItem, collection.RemoveItem).
/// They do not catch the aggregate's exceptions either. ExceptionMiddleware turns
/// CollectionRuleViolationException into a 400 ProblemDetails and
/// CollectionItemNotFoundException into a 404 ProblemDetails, in one place.
/// </summary>
public static class CollectionEndpointExtensions
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections").WithTags("Collections");

        // Create a collection
        group.MapPost("/", async (
            CreateCollectionRequest request,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = new Collection(request.Name, request.OwnerId);   // throws if the name is invalid

            await repository.AddAsync(collection, cancellationToken);

            return Results.Created($"/api/collections/{collection.Id}", ToResponse(collection));
        })
        .WithName("CreateCollection")
        .Produces<CollectionResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem();

        // Read a collection
        group.MapGet("/{id:int}", async (
            int id,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(id, cancellationToken);

            return collection is null
                ? CollectionNotFound(id)
                : Results.Ok(ToResponse(collection));
        })
        .WithName("GetCollectionById")
        .Produces<CollectionResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        // Add a quote to a collection
        group.MapPost("/{id:int}/items", async (
            int id,
            AddQuoteToCollectionRequest request,
            ICollectionRepository repository,
            IQuoteRepository quotes,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(id, cancellationToken);
            if (collection is null)
                return CollectionNotFound(id);

            if (request.QuoteId > 0 && await quotes.GetByIdAsync(request.QuoteId, cancellationToken) is null)
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Quote not found",
                    detail: $"Quote {request.QuoteId} does not exist.");

            collection.AddItem(request.QuoteId);   // throws if the quote is already there, or the collection is full

            await repository.UpdateAsync(collection, cancellationToken);

            return Results.Ok(ToResponse(collection));
        })
        .WithName("AddQuoteToCollection")
        .Produces<CollectionResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        // Remove a quote from a collection
        group.MapDelete("/{id:int}/items/{quoteId:int}", async (
            int id,
            int quoteId,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            var collection = await repository.GetByIdAsync(id, cancellationToken);
            if (collection is null)
                return CollectionNotFound(id);

            collection.RemoveItem(quoteId);   // throws if the quote is not in the collection

            await repository.UpdateAsync(collection, cancellationToken);

            return Results.NoContent();
        })
        .WithName("RemoveQuoteFromCollection")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static IResult CollectionNotFound(int id) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Collection not found",
        detail: $"Collection {id} does not exist.");

    private static CollectionResponse ToResponse(Collection collection) => new(
        collection.Id,
        collection.Name,
        collection.OwnerId,
        collection.Items.Select(item => new CollectionItemResponse(item.QuoteId, item.AddedAt)).ToList());
}
