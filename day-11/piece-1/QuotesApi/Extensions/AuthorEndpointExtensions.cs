using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

/// <summary>
/// Day 11: a deliberately slow endpoint to profile.
///
///   GET /api/authors/latest-quotes/slow   every author with their 3 newest quotes
///
/// Slow for two reasons:
///   1. N+1 queries (here, in the code): one query for the authors, then one query PER author.
///   2. Missing index (in the database): sql/02-drop-index.sql removes IX_Quotes_AuthorId_CreatedAt,
///      so every per-author query scans the whole Quotes table and sorts it.
///
/// The endpoint uses QuotesDbContext directly (not IQuoteRepository) so the query is visible in one place.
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

        return endpoints;
    }
}
