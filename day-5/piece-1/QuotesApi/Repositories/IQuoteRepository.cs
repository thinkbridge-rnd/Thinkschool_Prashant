using QuotesApi.DTOs;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{
    Task<(IReadOnlyList<Quote> Items, int TotalCount)> GetPageAsync(
        int page, int size, CancellationToken cancellationToken);

    Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Every author with their quote count and latest quote, in ONE query, ordered by author.
    /// (Replaces the per-author lookups that the service used to call in a loop: an N+1.)
    /// </summary>
    Task<IReadOnlyList<AuthorSummaryResponse>> GetAuthorSummariesAsync(CancellationToken cancellationToken);
}
