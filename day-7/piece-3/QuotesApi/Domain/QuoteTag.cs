namespace QuotesApi.Domain;

/// <summary>
/// Links a quote to a tag (Day 7 Piece 3): a quote has many tags, a tag is on many quotes.
/// Primary key (QuoteId, TagId), so a quote cannot carry the same tag twice.
/// </summary>
public sealed class QuoteTag
{
    // Used by EF Core to materialize rows.
    private QuoteTag() { }

    public int QuoteId { get; private set; }

    public int TagId { get; private set; }
}
