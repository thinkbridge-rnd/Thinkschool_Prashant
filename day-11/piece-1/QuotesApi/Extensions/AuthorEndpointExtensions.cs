using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

/// <summary>
/// Day 11: "every author with their 3 newest quotes", written two ways.
///
///   GET /api/authors/latest-quotes/slow   the deliberately slow version: N+1 queries
///   GET /api/authors/latest-quotes/fast   the fix: one query
///
/// Both return exactly the same JSON, so only the profiling shows the difference.
/// The other half of the slowness, the missing index, is in the database, not here:
/// sql/02-drop-index.sql removes IX_Quotes_AuthorId_CreatedAt and sql/04-add-index.sql puts it back.
///
/// The endpoints use QuotesDbContext directly (not IQuoteRepository) so the query is visible in one place.
/// </summary>
public static class AuthorEndpointExtensions
{
    private const int QuotesPerAuthor = 3;

    public static IEndpointRouteBuilder MapAuthorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/authors").WithTags("Authors (Day 11 profiling)");

        // SLOW: 1 query for the authors + 1 query PER author = N+1 round trips.
        // With 100 authors that is 101 SQL commands for one HTTP request.
        group.MapGet("/latest-quotes/slow", async (QuotesDbContext db, CancellationToken ct) =>
        {
            // Query 1: all authors.
            var authors = await db.Authors
                .AsNoTracking()
                .OrderBy(a => a.Id)
                .ToListAsync(ct);

            var result = new List<AuthorLatestQuotesResponse>();

            foreach (var author in authors)
            {
                // Queries 2..N+1: one round trip per author, inside the loop.
                var latest = await db.Quotes
                    .AsNoTracking()
                    .Where(q => q.AuthorId == author.Id)
                    .OrderByDescending(q => q.CreatedAt)
                    .Take(QuotesPerAuthor)
                    .Select(q => q.Text)
                    .ToListAsync(ct);

                result.Add(new AuthorLatestQuotesResponse(author.Id, author.Name, latest));
            }

            return result;
        })
        .AllowAnonymous()
        .WithName("GetAuthorsLatestQuotesSlow");

        // FAST: the same data in ONE query. EF Core turns the inner quotes query into a
        // ROW_NUMBER() ... PARTITION BY AuthorId subquery and joins it to Authors.
        group.MapGet("/latest-quotes/fast", async (QuotesDbContext db, CancellationToken ct) =>
        {
            return await db.Authors
                .AsNoTracking()
                .OrderBy(a => a.Id)
                .Select(a => new AuthorLatestQuotesResponse(
                    a.Id,
                    a.Name,
                    db.Quotes
                        .Where(q => q.AuthorId == a.Id)
                        .OrderByDescending(q => q.CreatedAt)
                        .Take(QuotesPerAuthor)
                        .Select(q => q.Text)
                        .ToList()))
                .ToListAsync(ct);
        })
        .AllowAnonymous()
        .WithName("GetAuthorsLatestQuotesFast");

        return endpoints;
    }
}
