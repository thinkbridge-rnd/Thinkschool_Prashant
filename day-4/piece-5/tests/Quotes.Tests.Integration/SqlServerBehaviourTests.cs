using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Auth;
using QuotesApi.Contracts;

namespace Quotes.Tests.Integration;

/// <summary>
/// Behaviour that only a real SQL Server shows: the reason this piece exists. In-memory SQLite
/// would pass or skip every one of these for the wrong reason (no length limits, binary
/// collation, one writer at a time, text timestamps).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerBehaviourTests(SqlServerFixture sqlServer)
{
    // ----- Datetime precision -----

    [Fact]
    public async Task Login_RefreshTokenTimestamps_RoundTripToTheTick()
    {
        // Arrange: a clock time with sub-millisecond ticks (SQL Server "datetime" would round
        // these to 1/300 s; the migration must use datetime2(7))
        await using var api = new QuotesApiFactory(sqlServer);
        api.Clock.Advance(TimeSpan.FromTicks(1_234 - api.Clock.UtcNow.Ticks % 10_000));
        var issuedAt = api.Clock.UtcNow;

        // Act
        await api.LoginAsync();

        // Assert
        var stored = await api.QueryDbAsync(db => db.RefreshTokens.SingleAsync());
        stored.CreatedAt.Ticks.Should().Be(issuedAt.Ticks);
        stored.ExpiresAt.Ticks.Should().Be(issuedAt.AddDays(7).Ticks);
    }

    // ----- Collation -----

    [Fact]
    public async Task UsersTable_EmailsDifferingOnlyInCase_AreRejectedByTheUniqueIndex()
    {
        // Arrange: SQL Server's default collation (SQL_Latin1_General_CP1_CI_AS) is case-insensitive,
        // so the unique index treats these as the same email. The app stores emails lower-cased.
        await using var api = new QuotesApiFactory(sqlServer);
        await api.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO Users (Email, PasswordHash) VALUES ('casey@example.com', 'x')"));

        // Act
        var insertUpperCase = () => api.QueryDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO Users (Email, PasswordHash) VALUES ('CASEY@EXAMPLE.COM', 'x')"));

        // Assert: 2601 = duplicate key in a unique index
        (await insertUpperCase.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(2601);
    }

    [Fact]
    public async Task Login_EmailInDifferentCase_FindsTheSameUser()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        await api.SeedUserAsync("casey@example.com");
        using var client = api.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest("  Casey@Example.COM ", QuotesApiFactory.Password));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ----- Column lengths -----

    [Fact]
    public async Task QuotesTable_TextLongerThanColumn_IsRejectedByTheDatabase()
    {
        // Arrange: SQLite ignores declared lengths; SQL Server enforces nvarchar(1000).
        // The domain already caps text at 1000 chars; this proves the schema backs it up.
        await using var api = new QuotesApiFactory(sqlServer);
        var tooLong = new string('x', 1001);

        // Act
        var insert = () => api.QueryDbAsync(db => db.Database.ExecuteSqlAsync(
            $"INSERT INTO Quotes (Author, Text, IsDeleted) VALUES ('Seneca', {tooLong}, 0)"));

        // Assert: 2628 = string or binary data would be truncated
        (await insert.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(2628);
    }

    // ----- Transaction isolation / concurrency -----

    [Fact]
    public async Task Refresh_SameTokenSentConcurrently_ExactlyOneSucceedsAndTheChainIsRevoked()
    {
        // Arrange
        await using var api = new QuotesApiFactory(sqlServer);
        var login = await api.LoginAsync();
        using var client = api.CreateClient();

        // Act: five clients race to rotate the same refresh token
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(login.RefreshToken))));

        // Assert: one winner; the rest are treated as reuse (never a 500 from a deadlock)
        responses.Select(r => r.StatusCode).Should()
            .ContainSingle(s => s == HttpStatusCode.OK)
            .And.OnlyContain(s => s == HttpStatusCode.OK || s == HttpStatusCode.Unauthorized);
        var hash = RefreshTokenService.Hash(login.RefreshToken);
        var familyId = await api.QueryDbAsync(db => db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => t.FamilyId).SingleAsync());
        var family = await api.QueryDbAsync(db => db.RefreshTokens.Where(t => t.FamilyId == familyId).ToListAsync());
        family.Should().HaveCount(2).And.OnlyContain(t => t.RevokedAt != null, "the losers' reuse revokes the whole chain");
    }
}
