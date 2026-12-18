namespace QuotesApi.Domain;

/// <summary>
/// A tag on quotes (Day 7 Piece 3), e.g. "mind", "wisdom", "classic". Each tag belongs to one Category.
/// The same name may exist in two categories, e.g. "mind" in both "philosophy" and "science";
/// (CategoryId, Name) is unique. The "classic" and "modern" tags of the "era" category define those two sets of quotes.
/// </summary>
public sealed class Tag
{
    public const int NameMaxLength = 50;

    // Used by EF Core to materialize rows.
    private Tag() { }

    public int Id { get; private set; }

    /// <summary>Foreign key to Categories.Id.</summary>
    public int CategoryId { get; private set; }

    public string Name { get; private init; } = string.Empty;
}
