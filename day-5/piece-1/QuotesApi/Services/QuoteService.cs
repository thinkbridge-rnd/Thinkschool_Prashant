using QuotesApi.DTOs;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Telemetry;

namespace QuotesApi.Services;

/// <summary>Quote use cases. Controllers handle HTTP; repositories handle SQL; this sits between.</summary>
public interface IQuoteService
{
    Task<PagedQuotesResponse> GetPageAsync(int page, int size, CancellationToken cancellationToken);
    Task<QuoteResponse?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<Result<QuoteResponse>> CreateAsync(CreateQuoteRequest request, string ownerId, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Every author with how many quotes they have and their latest quote.</summary>
    Task<IReadOnlyList<AuthorSummaryResponse>> GetAuthorSummariesAsync(CancellationToken cancellationToken);
}

public sealed class QuoteService(IQuoteRepository quotes, ILogger<QuoteService> logger) : IQuoteService
{
    public async Task<PagedQuotesResponse> GetPageAsync(int page, int size, CancellationToken cancellationToken)
    {
        var result = await quotes.GetPageAsync(page, size, cancellationToken);
        var items = result.Items.Select(ToResponse).ToArray();
        var totalPages = (int)Math.Ceiling(result.TotalCount / (double)size);
        return new PagedQuotesResponse(page, size, result.TotalCount, totalPages, items);
    }

    public async Task<QuoteResponse?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetByIdAsync(id, cancellationToken);
        return quote is null ? null : ToResponse(quote);
    }

    public async Task<Result<QuoteResponse>> CreateAsync(
        CreateQuoteRequest request, string ownerId, CancellationToken cancellationToken)
    {
        var result = Quote.Create(request.Author, request.Text, ownerId);
        if (!result.IsSuccess)
            return Result<QuoteResponse>.Failure(result.Errors);

        var created = await quotes.AddAsync(result.Value!, cancellationToken);
        logger.LogInformation("Created quote {QuoteId} for user {UserId}", created.Id, ownerId);
        return Result<QuoteResponse>.Success(ToResponse(created));
    }

    public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
        quotes.DeleteAsync(id, cancellationToken);

    public async Task<IReadOnlyList<AuthorSummaryResponse>> GetAuthorSummariesAsync(CancellationToken cancellationToken)
    {
        // Custom span: groups all the work of this use case under one node in the trace.
        using var activity = Tracing.Source.StartActivity("get-author-summaries");

        // Day 5 fix: one grouped query instead of 1 + 2 × N (see README). The N+1 version asked the
        // repository for the author names, then for each author's count and latest quote in a loop:
        // 201 sequential SQL round trips for 100 authors.
        var summaries = await quotes.GetAuthorSummariesAsync(cancellationToken);

        activity?.SetTag("authors.count", summaries.Count);
        return summaries;
    }

    private static QuoteResponse ToResponse(Quote quote) => new(quote.Id, quote.Author, quote.Text);
}
