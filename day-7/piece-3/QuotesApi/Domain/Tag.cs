namespace QuotesApi.Domain;

/// <summary>
/// A tag, grouped by category (Day 7 Piece 3). The same name may exist in two categories,
/// e.g. "mind" in both "philosophy" and "science"; (Category, Name) is unique.
/// The "era" category holds the "classic" and "modern" tags, which define those two sets of quotes.
/// </summary>
public sealed class Tag
{
    public const int NameMaxLength = 50;
    public const int CategoryMaxLength = 50;

    // Used by EF Core to materialize rows.
    private Tag() { }

    public int Id { get; private set; }

    public string Name { get; private init; } = string.Empty;

    public string Category { get; private init; } = string.Empty;
}
