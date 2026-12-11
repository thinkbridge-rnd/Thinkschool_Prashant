namespace QuotesApi.Domain;

public sealed class Quote
{
    public const int AuthorMaxLength = 200;
    public const int TextMaxLength = 1000;
    public const int OwnerIdMaxLength = 100;

    // Used by EF Core to materialize rows; application code must go through Create.
    private Quote() { }

    private Quote(string author, string text, string ownerId)
    {
        Author = author;
        Text = text;
        OwnerId = ownerId;
    }

    public int Id { get; private set; }

    public string Author { get; private init; } = string.Empty;

    // init-only: set once at construction, never changed afterwards.
    public string Text { get; private init; } = string.Empty;

    public bool IsDeleted { get; private set; }

    /// <summary>
    /// Who created the quote, as CallerIdentity.GetOwnerId gives it ("local:{sub}" or "entra:{oid}").
    /// Null only for quotes created before ownership was recorded.
    /// </summary>
    public string? OwnerId { get; private init; }

    public bool IsOwnedBy(string? ownerId) =>
        OwnerId is not null && ownerId is not null && string.Equals(OwnerId, ownerId, StringComparison.Ordinal);

    public static Result<Quote> Create(string? author, string? text, string? ownerId)
    {
        var errors = new List<DomainError>();
        var trimmedAuthor = author?.Trim();
        var trimmedText = text?.Trim();

        if (string.IsNullOrEmpty(trimmedAuthor))
            errors.Add(new("author", "Author is required."));
        else if (trimmedAuthor.Length > AuthorMaxLength)
            errors.Add(new("author", $"Author cannot exceed {AuthorMaxLength} characters."));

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
            : Result<Quote>.Success(new Quote(trimmedAuthor!, trimmedText!, ownerId!));
    }

    public void SoftDelete() => IsDeleted = true;
}
