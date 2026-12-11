namespace QuotesApi.Contracts;

public sealed record CreateQuoteRequest(string? Author, string? Text);
