using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

/// <summary>The "DemoData" section. Zero authors (the default) means no demo data.</summary>
public sealed record DemoDataOptions
{
    public const string SectionName = "DemoData";

    public int Authors { get; init; }
    public int QuotesPerAuthor { get; init; }
}

/// <summary>
/// Development only: fills the database with enough quotes to make a slow query visible in a trace
/// (Day 5). With a handful of rows an N+1 still answers in milliseconds; with 100 authors it does 201
/// round trips. The quotes are owned by "demo:seed", so they are easy to recognise and delete.
/// Idempotent: does nothing if demo quotes already exist.
/// </summary>
public static class DemoDataSeeder
{
    public const string DemoOwnerId = "demo:seed";

    /// <returns>The number of quotes added (0 if they were already there).</returns>
    public static async Task<int> SeedAsync(QuotesDbContext db, DemoDataOptions options, CancellationToken cancellationToken)
    {
        if (options.Authors <= 0 || options.QuotesPerAuthor <= 0)
            return 0;

        if (await db.Quotes.AnyAsync(q => q.OwnerId == DemoOwnerId, cancellationToken))
            return 0;

        for (var a = 1; a <= options.Authors; a++)
        {
            for (var q = 1; q <= options.QuotesPerAuthor; q++)
            {
                var quote = Quote.Create($"Demo Author {a:D3}", $"Demo quote {q} of author {a:D3}.", DemoOwnerId);
                db.Quotes.Add(quote.Value!);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return options.Authors * options.QuotesPerAuthor;
    }
}
