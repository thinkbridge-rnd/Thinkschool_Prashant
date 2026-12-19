using QuotesApi.Models;

namespace QuotesApi.DTOs;

// Keeps the JSON shape the API had before the Authors table ("author" is still the name string).
public sealed record QuoteResponse(int Id, string Author, string Text, DateTime CreatedAt, string? OwnerId)
{
    public static QuoteResponse From(Quote q) => new(q.Id, q.Author.Name, q.Text, q.CreatedAt, q.OwnerId);
}
