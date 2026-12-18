using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public sealed class QuoteRepository : IQuoteRepository
{
    private readonly QuotesDbContext _db;
    private readonly ILogger<QuoteRepository> _logger;

    public QuoteRepository(QuotesDbContext db, ILogger<QuoteRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<(IReadOnlyList<Quote> Items, int TotalCount)> GetPageAsync(
        int page, int size, CancellationToken cancellationToken)
    {
        var totalCount = await _db.Quotes.CountAsync(cancellationToken);
        var items = await _db.Quotes
            .AsNoTracking()
            .Include(q => q.Author) // INNER JOIN Authors: the response shows the author's name
            .OrderBy(q => q.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        _logger.LogInformation(
            "Retrieved quote page {Page} with {ItemCount} items out of {TotalCount}",
            page, items.Count, totalCount);

        return (items, totalCount);
    }

    public async Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var quote = await _db.Quotes
            .AsNoTracking()
            .Include(q => q.Author)
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

        _logger.LogInformation("Quote lookup for ID {QuoteId}; Found: {Found}",
            id, quote is not null);
        return quote;
    }

    public async Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken)
    {
        // One row per author: reuse the stored author when the name exists, otherwise the new
        // Author the quote carries is inserted together with it (same SaveChanges, same transaction).
        // Two requests adding the same new author at once: the second hits the unique index on
        // Authors.Name and fails; it is rare enough for this API to leave it to ExceptionMiddleware.
        var existing = await _db.Authors
            .FirstOrDefaultAsync(a => a.Name == quote.Author.Name, cancellationToken);
        if (existing is not null)
            quote.UseExistingAuthor(existing);

        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Created quote with ID {QuoteId} for author {AuthorId}; new author: {NewAuthor}",
            quote.Id, quote.AuthorId, existing is null);
        return quote;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var quote = await _db.Quotes
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

        if (quote is null)
        {
            _logger.LogWarning("Cannot delete quote {QuoteId}: not found", id);
            return false;
        }

        quote.SoftDelete();
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Soft-deleted quote with ID {QuoteId}", id);
        return true;
    }
}
