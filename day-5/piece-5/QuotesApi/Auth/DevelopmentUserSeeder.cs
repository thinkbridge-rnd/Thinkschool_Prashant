using QuotesApi.Domain;
using QuotesApi.Infrastructure;

namespace QuotesApi.Auth;

/// <summary>
/// Creates a local test account (there is no registration endpoint). Program.cs only
/// calls this in the Development environment, with credentials read from User Secrets
/// ("SeedUser:Email" / "SeedUser:Password"); nothing is seeded if they are not set.
/// </summary>
public static class DevelopmentUserSeeder
{
    /// <returns>True if the user was created; false if it already existed (idempotent).</returns>
    public static async Task<bool> SeedAsync(
        IUserRepository users, string email, string password, CancellationToken cancellationToken)
    {
        if (await users.GetByEmailAsync(email, cancellationToken) is not null)
            return false;

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(password);
        await users.AddAsync(new User(email, passwordHash), cancellationToken);
        return true;
    }
}
