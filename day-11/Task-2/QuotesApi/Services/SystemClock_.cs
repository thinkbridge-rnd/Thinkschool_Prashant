namespace QuotesApi.Services;

// Trailing underscore (same as day-2 Piece-1) avoids a clash with ASP.NET's own SystemClock type.
public class SystemClock_ : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
