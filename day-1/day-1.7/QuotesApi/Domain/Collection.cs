using QuotesApi.Domain.ValueObjects;

namespace QuotesApi.Domain;

/// <summary>
/// Aggregate root: a named, curated set of quotes owned by a user.
/// Every change goes through this class, and every invariant is checked here:
///  - Name is required and 3-80 characters (after trimming)
///  - at most 50 items
///  - no duplicate QuoteIds
/// A broken rule throws <see cref="CollectionRuleViolationException"/>.
/// </summary>
public sealed class Collection
{
    public const int NameMinLength = 3;
    public const int NameMaxLength = 80;
    public const int MaxItems = 50;

    private readonly List<CollectionItem> _items = [];

    // Required by Entity Framework Core
    private Collection()
    {
    }

    public Collection(string name, int ownerId)
    {
        if (ownerId <= 0)
            throw new CollectionRuleViolationException("ownerId", "OwnerId must be greater than zero.");

        Name = ValidateName(name);
        OwnerId = ownerId;
    }

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int OwnerId { get; private set; }

    public IReadOnlyCollection<CollectionItem> Items => _items.AsReadOnly();

    public void AddItem(int quoteId)
    {
        if (quoteId <= 0)
            throw new CollectionRuleViolationException("quoteId", "QuoteId must be greater than zero.");

        if (_items.Any(item => item.QuoteId == quoteId))
            throw new CollectionRuleViolationException("quoteId", $"Quote {quoteId} is already in this collection.");

        if (_items.Count >= MaxItems)
            throw new CollectionRuleViolationException("items", $"A collection cannot contain more than {MaxItems} quotes.");

        _items.Add(new CollectionItem(quoteId, DateTimeOffset.UtcNow));
    }

    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(item => item.QuoteId == quoteId)
            ?? throw new CollectionItemNotFoundException(quoteId);

        _items.Remove(item);
    }

    public void Rename(string name) => Name = ValidateName(name);

    private static string ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new CollectionRuleViolationException("name", "Collection name is required.");

        var trimmed = name.Trim();
        if (trimmed.Length is < NameMinLength or > NameMaxLength)
            throw new CollectionRuleViolationException("name",
                $"Collection name must be between {NameMinLength} and {NameMaxLength} characters.");

        return trimmed;
    }
}
