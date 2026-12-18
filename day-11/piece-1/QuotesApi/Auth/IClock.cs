namespace QuotesApi.Auth;

public interface IClock
{
    DateTime UtcNow { get; }
}

/// <summary>The real clock, registered as a singleton.</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
