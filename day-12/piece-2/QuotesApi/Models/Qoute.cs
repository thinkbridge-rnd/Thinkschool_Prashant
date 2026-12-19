
namespace QuotesApi.Models;

public class Quote
{
    // One source of truth for the length rules (used by the DTO attributes and by QuoteFactory).
    public const int AuthorMinLength = 2;
    public const int AuthorMaxLength = 100;
    public const int TextMinLength = 5;
    public const int TextMaxLength = 500;

    public int Id { get; set; }

    // Foreign key to Authors.Id. The author's name now lives in the Authors table.
    public int AuthorId { get; set; }

    public Author Author { get; set; } = null!;

    public string Text { get; set; } = string.Empty;

    // Set by QuoteFactory from IClock (no hidden DateTime.UtcNow, so it is testable).
    public DateTime CreatedAt { get; set; }

    // Id of the creator: Entra "oid" or local "sub". Null for quotes created before ownership existed.
    public string? OwnerId { get; set; }
}
