namespace QuotesApi.Domain;

public sealed class Quote
{
    public const int TextMaxLength = 1000;
    public const int OwnerIdMaxLength = 100;

    // Used by EF Core to materialize rows; application code must go through Create.
    private Quote() { }

    private Quote(Author author, string text, string ownerId, DateTime createdAt)
    {
        Author = author;
        Text = text;
        OwnerId = ownerId;
        CreatedAt = createdAt;
    }

    public int Id { get; private set; }

    /// <summary>Foreign key to Authors.Id (Day 7 Piece 1).</summary>
    public int AuthorId { get; private set; }

    /// <summary>
    /// The author. A new quote starts with a new Author built from the name it was given;
    /// QuoteRepository.AddAsync swaps it for the stored one when that name already exists.
    /// </summary>
    public Author Author { get; private set; } = null!;

    // init-only: set once at construction, never changed afterwards.
    public string Text { get; private init; } = string.Empty;

    /// <summary>When the quote was created, UTC. Orders an author's quotes: the latest one is the most recent.</summary>
    public DateTime CreatedAt { get; private init; }

    public bool IsDeleted { get; private set; }

    /// <summary>
    /// Who created the quote, as CallerIdentity.GetOwnerId gives it ("local:{sub}" or "entra:{oid}").
    /// Null only for quotes created before ownership was recorded.
    /// </summary>
    public string? OwnerId { get; private init; }

    public bool IsOwnedBy(string? ownerId) =>
        OwnerId is not null && ownerId is not null && string.Equals(OwnerId, ownerId, StringComparison.Ordinal);

    public static Result<Quote> Create(string? author, string? text, string? ownerId, DateTime createdAtUtc)
    {
        var errors = new List<DomainError>();
        var trimmedAuthor = author?.Trim();
        var trimmedText = text?.Trim();

        if (string.IsNullOrEmpty(trimmedAuthor))
            errors.Add(new("author", "Author is required."));
        else if (trimmedAuthor.Length > Author.NameMaxLength)
            errors.Add(new("author", $"Author cannot exceed {Author.NameMaxLength} characters."));

        if (string.IsNullOrEmpty(trimmedText))
            errors.Add(new("text", "Text is required."));
        else if (trimmedText.Length > TextMaxLength)
            errors.Add(new("text", $"Text cannot exceed {TextMaxLength} characters."));

        if (string.IsNullOrWhiteSpace(ownerId))
            errors.Add(new("owner", "Owner is required."));
        else if (ownerId.Length > OwnerIdMaxLength)
            errors.Add(new("owner", $"Owner cannot exceed {OwnerIdMaxLength} characters."));

        return errors.Count > 0
            ? Result<Quote>.Failure(errors)
            : Result<Quote>.Success(new Quote(new Author(trimmedAuthor!), trimmedText!, ownerId!, createdAtUtc));
    }

    /// <summary>
    /// Points the quote at an author that is already stored (same name), instead of inserting a new one.
    /// Case is ignored, like the database's default collation does when it looks the name up.
    /// </summary>
    public void UseExistingAuthor(Author author)
    {
        if (!string.Equals(author.Name, Author.Name, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The stored author must have the same name.", nameof(author));
        Author = author;
    }

    public void SoftDelete() => IsDeleted = true;
}
