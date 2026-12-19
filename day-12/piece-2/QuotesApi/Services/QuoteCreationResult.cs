using QuotesApi.Models;

namespace QuotesApi.Services;

/// <summary>Either a valid Quote, or the reasons one could not be created (keyed by property name).</summary>
public sealed record QuoteCreationResult
{
    public Quote? Quote { get; private init; }

    public IReadOnlyDictionary<string, string[]> Errors { get; private init; } =
        new Dictionary<string, string[]>();

    public bool IsSuccess => Quote is not null;

    public static QuoteCreationResult Success(Quote quote) => new() { Quote = quote };

    public static QuoteCreationResult Failure(IReadOnlyDictionary<string, string[]> errors) =>
        new() { Errors = errors };
}
