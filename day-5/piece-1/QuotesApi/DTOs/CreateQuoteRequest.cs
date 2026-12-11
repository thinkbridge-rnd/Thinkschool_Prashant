namespace QuotesApi.DTOs;

public sealed record CreateQuoteRequest(string? Author, string? Text);
