
using QuotesApi.DTOs;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{

    Task<List<AuthorWithQuotes>> Slow( //task=promise
       int authorCount,
       CancellationToken cancellationToken);

    // Day 11 Task 2: same result as Slow, in one SQL query (no N+1).
    Task<List<AuthorWithQuotes>> Fast(
       int authorCount,
       CancellationToken cancellationToken);

    Task<List<Quote>> GetAllAsync( //task=promise
        int page,
        int size,
        CancellationToken cancellationToken);

    Task<Quote?> GetByIdAsync( //?=result can be null
        int id,
        CancellationToken cancellationToken);

    Task<Quote> AddAsync(
        Quote quote,
        CancellationToken cancellationToken);

    Task<List<AuthorSummary>> GetAuthorSummariesAsync(
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken);
}
