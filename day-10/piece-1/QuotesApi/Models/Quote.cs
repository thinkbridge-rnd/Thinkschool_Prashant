namespace QuotesApi.Models;

// One row in the Quotes table.
public class Quote
{
    public int Id { get; set; }
    public string Author { get; set; } = "";
    public string Text { get; set; } = "";
    public string Category { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
