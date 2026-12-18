namespace QuotesApi.Services;

public interface IQuoteFactory
{
    QuoteCreationResult Create(string? author, string? text, string? ownerId = null);
}
