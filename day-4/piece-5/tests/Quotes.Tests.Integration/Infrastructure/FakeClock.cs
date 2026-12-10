using QuotesApi.Auth;

namespace Quotes.Tests.Integration.Infrastructure;
public sealed class FakeClock : IClock
{
    public DateTime UtcNow { get; private set; } = DateTime.UtcNow;

    public void Advance(TimeSpan by) => UtcNow += by;
}
