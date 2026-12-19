namespace QuotesApi.Models;

// Join table: one quote can have many tags, one tag can be on many quotes.
public class QuoteTag
{
    public int QuoteId { get; set; }

    public int TagId { get; set; }
}
