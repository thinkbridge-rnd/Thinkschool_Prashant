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
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken);

        _logger.LogInformation("Quote lookup for ID {QuoteId}; Found: {Found}",
            id, quote is not null);
        return quote;
    }

    public async Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken)
    {
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Created quote with ID {QuoteId}", quote.Id);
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
