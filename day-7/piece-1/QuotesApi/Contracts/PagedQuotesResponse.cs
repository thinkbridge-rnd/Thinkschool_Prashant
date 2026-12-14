namespace QuotesApi.Contracts;

public sealed record PagedQuotesResponse(
    int Page,
    int Size,
    int TotalCount,
    int TotalPages,
    IReadOnlyList<QuoteResponse> Items);
