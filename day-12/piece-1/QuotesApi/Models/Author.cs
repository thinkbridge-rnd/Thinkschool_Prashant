namespace QuotesApi.Models;

public class Author
{
    public int Id { get; set; }

    // Unique (case-insensitive). One row per author, quotes point to it via Quote.AuthorId.
    public string Name { get; set; } = string.Empty;

    public List<Quote> Quotes { get; set; } = [];
}
