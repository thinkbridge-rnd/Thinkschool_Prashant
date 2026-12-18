using QuotesApi.DTOs;

namespace QuotesApi.Services;

public interface IAuthService
{
    Task<Guid?> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken);

    Task<AuthTokenResponse?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken);

    Task<AuthTokenResponse?> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken);

    Task LogoutAsync(
        string refreshToken,
        CancellationToken cancellationToken);
}
