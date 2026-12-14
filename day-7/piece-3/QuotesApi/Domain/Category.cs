namespace QuotesApi.Domain;

/// <summary>
/// A group of tags (Day 7 Piece 3), e.g. "era", "philosophy", "science". Name is unique.
/// Quotes are never linked to a category directly, only to tags; a tag belongs to one category.
/// </summary>
public sealed class Category
{
    public const int NameMaxLength = 50;

    // Used by EF Core to materialize rows.
    private Category() { }

    public int Id { get; private set; }

    public string Name { get; private init; } = string.Empty;
}
