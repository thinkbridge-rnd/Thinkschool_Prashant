
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.DTOs;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class QuoteRepository : IQuoteRepository
{
    private readonly QuotesDbContext _context;
    private readonly ILogger<QuoteRepository> _logger;

    public QuoteRepository(
        QuotesDbContext context,
        ILogger<QuoteRepository> logger)
    {
        _context = context;
        _logger = logger;
    }



    // authorCount = how many authors to load. Each one costs one more query (N+1),
    // so the request's time grows with it: 1 + authorCount queries in total.
    public async Task<List<AuthorWithQuotes>> Slow( //task=promise
       int authorCount,
       CancellationToken cancellationToken)
    {
        var authors = await _context.Authors
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .Take(authorCount)
            .ToListAsync(cancellationToken);

        var result = new List<AuthorWithQuotes>();

        foreach (var author in authors) // N+1: one query per author
        {
            // No Console.WriteLine here: console writes are serialized, so under load every request
            // queued behind the others' printing and the timings measured the console, not the N+1.
            // The SQL is still visible in EF Core's log (appsettings.Development.json: Database.Command = Debug).
            var quotes = await _context.Quotes
                .AsNoTracking()
                .Where(q => q.AuthorId == author.Id)
                .ToListAsync(cancellationToken);

            result.Add(new AuthorWithQuotes(
                author.Name,
                quotes.Select(q => new QuoteResponse(q.Id, author.Name, q.Text, q.CreatedAt, q.OwnerId)).ToList()));
        }
        return result;
    }

    // Day 11 Task 2: the fix for Slow. Same result, ONE SQL query whatever authorCount is.
    // The whole thing is a single LINQ query with a projection: EF Core translates the inner
    // a.Quotes.Select(...) into a LEFT JOIN, instead of us running one query per author in a loop.
    // Only the columns the response needs are read (no entity tracking, no Author entity per quote).
    public async Task<List<AuthorWithQuotes>> Fast(
       int authorCount,
       CancellationToken cancellationToken)
    {
        return await _context.Authors
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .Take(authorCount)
            .Select(a => new AuthorWithQuotes(
                a.Name,
                a.Quotes
                    .Select(q => new QuoteResponse(q.Id, a.Name, q.Text, q.CreatedAt, q.OwnerId))
                    .ToList()))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<Quote>> GetAllAsync(
        int page,
        int size,
        CancellationToken cancellationToken)
    {
        return await _context.Quotes
            .AsNoTracking()
            .Include(q => q.Author) // INNER JOIN Authors
            .OrderBy(q => q.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);
    }

    public async Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return await _context.Quotes
            .AsNoTracking()
            .Include(q => q.Author)
            .FirstOrDefaultAsync(
                q => q.Id == id,
                cancellationToken);
    }

    public async Task<Quote> AddAsync(
        Quote quote,
        CancellationToken cancellationToken)
    {
        // Reuse the author row if the name exists already (collation makes this case-insensitive).
        var name = quote.Author.Name;
        var author = await _context.Authors
            .FirstOrDefaultAsync(a => a.Name == name, cancellationToken);
        if (author is not null)
        {
            quote.Author = author;
        }

        await _context.Quotes.AddAsync(
            quote,
            cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Created quote {QuoteId} for user {UserId}",
            quote.Id,
            quote.OwnerId);

        return quote;
    }

    // A CTE cannot be written in LINQ, so this is raw SQL mapped straight onto a DTO.
    public async Task<List<AuthorSummary>> GetAuthorSummariesAsync(
        CancellationToken cancellationToken)
    {
        return await _context.Database
            .SqlQueryRaw<AuthorSummary>(AuthorSummarySql)
            .ToListAsync(cancellationToken);
    }

    private const string AuthorSummarySql = """
        WITH QuoteCounts AS (
            SELECT AuthorId, COUNT(*) AS QuoteCount
            FROM Quotes
            GROUP BY AuthorId
        ),
        RankedQuotes AS (
            SELECT Id, AuthorId, [Text], CreatedAt,
                   ROW_NUMBER() OVER (PARTITION BY AuthorId ORDER BY CreatedAt DESC, Id DESC) AS rn
            FROM Quotes
        )
        SELECT a.Id AS AuthorId,
               a.Name AS Author,
               COALESCE(c.QuoteCount, 0) AS QuoteCount,
               r.Id AS LatestQuoteId,
               r.[Text] AS LatestQuoteText,
               r.CreatedAt AS LatestQuoteAt
        FROM Authors a
        LEFT JOIN QuoteCounts c ON c.AuthorId = a.Id
        LEFT JOIN RankedQuotes r ON r.AuthorId = a.Id AND r.rn = 1
        ORDER BY QuoteCount DESC, Author
        """;

    public async Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var quote = await _context.Quotes
            .FirstOrDefaultAsync(
                q => q.Id == id,
                cancellationToken);

        if (quote is null)
        {
            return false;
        }

        _context.Quotes.Remove(quote);

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Deleted quote with ID {QuoteId}",
            id);

        return true;
    }
}
