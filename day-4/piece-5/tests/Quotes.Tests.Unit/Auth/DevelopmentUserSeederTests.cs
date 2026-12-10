using NSubstitute;
using QuotesApi.Auth;
using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// Program.cs seeds the development account on every startup, so seeding must be idempotent
/// and must never store the plain-text password.
/// </summary>
public sealed class DevelopmentUserSeederTests
{
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();

    [Fact]
    public async Task SeedAsync_NewEmail_AddsUserWithBcryptHashOfThePassword()
    {
        User? added = null;
        await _users.AddAsync(Arg.Do<User>(u => added = u), Arg.Any<CancellationToken>());

        var created = await DevelopmentUserSeeder.SeedAsync(_users, "dev@example.com", "S3cret-pass", CancellationToken.None);

        created.Should().BeTrue();
        added!.Email.Should().Be("dev@example.com");
        added.PasswordHash.Should().NotContain("S3cret-pass");
        BCrypt.Net.BCrypt.Verify("S3cret-pass", added.PasswordHash).Should().BeTrue();
    }

    [Fact]
    public async Task SeedAsync_EmailAlreadyExists_ReturnsFalseAndAddsNothing()
    {
        _users.GetByEmailAsync("dev@example.com", Arg.Any<CancellationToken>())
            .Returns(new User("dev@example.com", "existing-hash"));

        var created = await DevelopmentUserSeeder.SeedAsync(_users, "dev@example.com", "S3cret-pass", CancellationToken.None);

        created.Should().BeFalse();
        await _users.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
