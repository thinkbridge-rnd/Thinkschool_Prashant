namespace QuotesApi.DTOs;

public record QuoteReadModel(
    int Id,
    string Text,
    int AuthorId,
    string AuthorName,
    DateTime CreatedAt
);