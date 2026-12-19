using QuotesApi.DTOs;

public record AuthorWithQuotes(string Author, List<QuoteResponse> Quotes);