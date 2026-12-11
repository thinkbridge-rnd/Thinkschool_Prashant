namespace QuotesApi.DTOs;

/// <summary>One author: how many quotes they have and the text of their most recent one.</summary>
public sealed record AuthorSummaryResponse(string Author, int QuoteCount, string LatestQuote);
