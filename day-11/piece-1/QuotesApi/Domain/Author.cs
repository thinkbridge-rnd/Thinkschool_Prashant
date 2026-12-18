namespace QuotesApi.Domain;

/// <summary>
/// An author, stored once in the Authors table. Quotes point at it through Quote.AuthorId (Day 7 Piece 1):
/// before this, every quote carried the author's name as text, so there was nothing to join to.
/// </summary>
public sealed class Author
{
    public const int NameMaxLength = 200;

    // Used by EF Core to materialize rows.
    private Author() { }

    internal Author(string name) => Name = name;

    public int Id { get; private set; }

    /// <summary>Unique (see QuotesDbContext): one row per author name.</summary>
    public string Name { get; private init; } = string.Empty;
}
