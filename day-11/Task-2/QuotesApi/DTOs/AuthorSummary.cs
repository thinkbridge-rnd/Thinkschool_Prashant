namespace QuotesApi.DTOs;

// One row of the "author + quote count + latest quote" report.
public sealed record AuthorSummary(
    int AuthorId,
    string Author,
    int QuoteCount,
    int? LatestQuoteId,
    string? LatestQuoteText,
    DateTime? LatestQuoteAt);
