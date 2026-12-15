namespace QuotesApi.Domain;

/// <summary>
/// Thrown by the <see cref="Collection"/> aggregate when a change would break one of its invariants
/// (name length, max items, duplicate quote, ...). <see cref="Field"/> names the input that broke the rule.
/// The API turns it into a 400 ProblemDetails (see Middleware/ExceptionMiddleware.cs).
/// </summary>
public sealed class CollectionRuleViolationException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

/// <summary>
/// Thrown by <see cref="Collection.RemoveItem"/> when the quote is not in the collection.
/// The API turns it into a 404 ProblemDetails.
/// </summary>
public sealed class CollectionItemNotFoundException(int quoteId)
    : Exception($"Quote {quoteId} is not in this collection.")
{
    public int QuoteId { get; } = quoteId;
}
