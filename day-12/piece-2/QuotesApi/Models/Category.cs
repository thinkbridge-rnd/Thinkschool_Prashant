namespace QuotesApi.Models;

// A group of tags, e.g. "Era" (classic, modern) or "Theme" (wisdom, courage).
public class Category
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public List<Tag> Tags { get; set; } = [];
}
