using QuotesApi.Models;

namespace QuotesApi.Services;

/// <summary>
/// The single place a Quote is born. It trims input, enforces the Quote invariants and stamps
/// CreatedAt from the injected clock. The HTTP layer's DataAnnotations give nice 400s first;
/// this is the guarantee for every other caller.
/// </summary>
public sealed class QuoteFactory(IClock clock) : IQuoteFactory
{
    public QuoteCreationResult Create(string? author, string? text, string? ownerId = null)
    {
        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        var errors = new Dictionary<string, string[]>();
        Check(errors, "Author", trimmedAuthor, Quote.AuthorMinLength, Quote.AuthorMaxLength);
        Check(errors, "Text", trimmedText, Quote.TextMinLength, Quote.TextMaxLength);
        if (errors.Count > 0)
        {
            return QuoteCreationResult.Failure(errors);
        }

        return QuoteCreationResult.Success(new Quote
        {
            // Unsaved placeholder: QuoteRepository.AddAsync swaps it for the existing Authors row (or inserts it).
            Author = new Author { Name = trimmedAuthor },
            Text = trimmedText,
            OwnerId = ownerId,
            CreatedAt = clock.UtcNow.UtcDateTime
        });
    }

    private static void Check(
        Dictionary<string, string[]> errors, string field, string value, int min, int max)
    {
        if (value.Length == 0)
        {
            errors[field] = [$"{field} is required."];
        }
        else if (value.Length < min)
        {
            errors[field] = [$"{field} must be at least {min} characters."];
        }
        else if (value.Length > max)
        {
            errors[field] = [$"{field} must be at most {max} characters."];
        }
    }
}
