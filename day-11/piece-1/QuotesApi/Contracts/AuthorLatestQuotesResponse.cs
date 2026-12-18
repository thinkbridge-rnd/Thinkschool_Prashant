namespace QuotesApi.Contracts;

/// <summary>One author with the text of their 3 newest quotes (Day 11). Both the slow and the fast endpoint return this.</summary>
public sealed record AuthorLatestQuotesResponse(int AuthorId, string Author, List<string> LatestQuotes);
