using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

/// <summary>
/// Day 11: a deliberately slow endpoint to profile, and its fix.
///
///   GET /api/authors/latest-quotes/slow    every author with their 3 newest quotes (deliberately slow)
///   GET /api/authors/latest-quotes/fixed   the same JSON, fixed: one query + the index put back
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

        // FIXED: the same JSON in ONE query (fixes the N+1). Run sql/04-add-index.sql first (fixes the missing index).
        //
        // OUTER APPLY = "for each author, run this small query": SQL Server seeks IX_Quotes_AuthorId_CreatedAt to the
        // author and reads the 3 newest rows, which the index already stores newest-first. So: 100 small index seeks,
        // 300 rows read, no full scan, no sort, no memory grant, and one round trip instead of 101.
        //
        // Why raw SQL: written in LINQ, EF Core turns "top 3 per author" into ROW_NUMBER() over ALL quotes, which reads
        // all 50,000 rows (plus 50,000 lookups for Text) and is slower than the N+1 under load. See the README.
        // "IsDeleted = 0" is written out because raw SQL skips the soft-delete query filter.
        group.MapGet("/latest-quotes/fixed", async (QuotesDbContext db, CancellationToken ct) =>
        {
            var rows = await db.Database.SqlQuery<AuthorQuoteRow>($"""
                SELECT a.Id AS AuthorId, a.Name AS Author, q.Text, q.CreatedAt
                FROM Authors AS a
                OUTER APPLY (
                    SELECT TOP (3) q.Text, q.CreatedAt
                    FROM Quotes AS q
                    WHERE q.AuthorId = a.Id AND q.IsDeleted = 0
                    ORDER BY q.CreatedAt DESC
                ) AS q
                """)
                .ToListAsync(ct);

            // 300 rows -> one entry per author, newest quote first (the same JSON as /slow).
            return rows
                .GroupBy(r => new { r.AuthorId, r.Author })
                .OrderBy(g => g.Key.AuthorId)
                .Select(g => new AuthorLatestQuotesResponse(
                    g.Key.AuthorId,
                    g.Key.Author,
                    g.Where(r => r.Text != null)
                        .OrderByDescending(r => r.CreatedAt)
                        .Select(r => r.Text!)
                        .ToList()))
                .ToList();
        })
        .AllowAnonymous()
        .WithName("GetAuthorsLatestQuotesFixed");

        return endpoints;
    }

    /// <summary>One row of the OUTER APPLY result: an author and one of their newest quotes (null if they have none).</summary>
    private sealed record AuthorQuoteRow(int AuthorId, string Author, string? Text, DateTime? CreatedAt);
}
