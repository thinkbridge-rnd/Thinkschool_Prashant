using QuotesApi.Auth;
using QuotesApi.DTOs;
using QuotesApi.Repositories;
using QuotesApi.Telemetry;

namespace QuotesApi.Services;

/// <summary>Sign-in use cases: password login, refresh-token rotation, logout.</summary>
public interface IAuthService
{
    /// <summary>Null when the email or password is wrong (one answer for both, on purpose).</summary>
    Task<LoginResponse?> LoginAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Null for every refresh failure (unknown, expired, revoked, reused).</summary>
    Task<LoginResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    Task LogoutAsync(string refreshToken, CancellationToken cancellationToken);
}

public sealed class AuthService(
    IUserRepository users,
    JwtTokenService tokens,
    RefreshTokenService refreshTokens) : IAuthService
{
    // Unknown emails still pay for a BCrypt check, so response time does not reveal which emails exist.
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()));

    public async Task<LoginResponse?> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await users.GetByEmailAsync(email, cancellationToken);

        // BCrypt is deliberately slow (most of a login's time) and no library traces it,
        // so it gets its own span. Unknown emails still pay for a hash: no user.id tag then.
        bool passwordValid;
        using (var activity = Tracing.Source.StartActivity("verify-password"))
        {
            activity?.SetTag("user.id", user?.Id);
            passwordValid = BCrypt.Net.BCrypt.Verify(password, user?.PasswordHash ?? DummyPasswordHash.Value);
            activity?.SetTag("auth.password_valid", user is not null && passwordValid);
        }

        if (user is null || !passwordValid)
            return null;

        var refreshToken = await refreshTokens.IssueAsync(user.Id, cancellationToken);
        var accessToken = tokens.CreateAccessToken(user, refreshToken.SessionId);
        return new LoginResponse(accessToken.Token, refreshToken.RefreshToken, accessToken.ExpiresInSeconds);
    }

    public async Task<LoginResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var rotated = await refreshTokens.RotateAsync(refreshToken, cancellationToken);
        if (rotated is null)
            return null;

        var accessToken = tokens.CreateAccessToken(rotated.User, rotated.SessionId);
        return new LoginResponse(accessToken.Token, rotated.RefreshToken, accessToken.ExpiresInSeconds);
    }

    public Task LogoutAsync(string refreshToken, CancellationToken cancellationToken) =>
        refreshTokens.RevokeAsync(refreshToken, cancellationToken);
}
