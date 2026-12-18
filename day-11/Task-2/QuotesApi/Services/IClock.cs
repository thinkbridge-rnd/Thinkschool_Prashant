namespace QuotesApi.Services;

/// <summary>The only way production code may ask "what time is it?", so tests can control time.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
