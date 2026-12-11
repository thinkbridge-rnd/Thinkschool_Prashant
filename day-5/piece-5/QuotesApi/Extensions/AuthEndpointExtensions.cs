using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class AuthEndpointExtensions
{
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()));

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", async (
            LoginRequest request,
            IUserRepository users,
            JwtTokenService tokens,
            RefreshTokenService refreshTokens,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["credentials"] = ["Email and password are required."]
                });

            var user = await users.GetByEmailAsync(request.Email, cancellationToken);

            // BCrypt is deliberately slow (most of a login's time) and no library traces it,
            // so it gets its own span. Unknown emails still pay for a hash: no user.id tag then.
            bool passwordValid;
            using (var activity = Tracing.Source.StartActivity("verify-password"))
            {
                activity?.SetTag("user.id", user?.Id);
                passwordValid = BCrypt.Net.BCrypt.Verify(
                    request.Password, user?.PasswordHash ?? DummyPasswordHash.Value);
                activity?.SetTag("auth.password_valid", user is not null && passwordValid);
            }

            if (user is null || !passwordValid)
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Invalid email or password.");

            var refreshToken = await refreshTokens.IssueAsync(user.Id, cancellationToken);
            var accessToken = tokens.CreateAccessToken(user, refreshToken.SessionId);
            return Results.Ok(new LoginResponse(
                accessToken.Token,
                refreshToken.RefreshToken,
                accessToken.ExpiresInSeconds));
        })
        .AllowAnonymous()
        .WithName("Login")
        .Produces<LoginResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapPost("/refresh", async (
            RefreshTokenRequest request,
            RefreshTokenService refreshTokens,
            JwtTokenService tokens,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
                return RefreshTokenRequired();

            var rotated = await refreshTokens.RotateAsync(request.RefreshToken, cancellationToken);

            // One message for every failure (unknown, expired, revoked, reused).
            if (rotated is null)
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Invalid or expired refresh token.");

            var accessToken = tokens.CreateAccessToken(rotated.User, rotated.SessionId);
            return Results.Ok(new LoginResponse(
                accessToken.Token,
                rotated.RefreshToken,
                accessToken.ExpiresInSeconds));
        })
        .AllowAnonymous()
        .WithName("RefreshToken")
        .Produces<LoginResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapPost("/logout", async (
            RefreshTokenRequest request,
            RefreshTokenService refreshTokens,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
                return RefreshTokenRequired();

            // Always 204, even for unknown or already-revoked tokens: the response
            // must not reveal whether a token exists.
            await refreshTokens.RevokeAsync(request.RefreshToken, cancellationToken);
            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithName("Logout")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem();

        // Who is calling, and which identity provider vouched for them.
        // IOptions: the issuer is fixed at startup, like the validator that checked this token.
        group.MapGet("/me", (ClaimsPrincipal user, IOptions<JwtOptions> jwt, CallerIdentity callers) =>
        {
            var issuer = user.FindFirstValue(JwtRegisteredClaimNames.Iss);
            var isLocal = string.Equals(issuer, jwt.Value.Issuer, StringComparison.Ordinal);

            return Results.Ok(new MeResponse(
                Scheme: isLocal ? AuthSchemes.LocalJwt : AuthSchemes.EntraId,
                Issuer: issuer,
                Subject: user.FindFirstValue(JwtRegisteredClaimNames.Sub),
                // Entra: "oid" is the user's stable ID across apps; "sub" is per app.
                ObjectId: user.FindFirstValue("oid"),
                Name: user.FindFirstValue("name"),
                Email: user.FindFirstValue(JwtRegisteredClaimNames.Email)
                    ?? user.FindFirstValue("preferred_username"),
                OwnerId: callers.GetOwnerId(user),
                Scopes: user.FindAll(Scopes.ClaimType).Select(c => c.Value).ToArray(),
                Roles: user.FindAll(Roles.ClaimType).Select(c => c.Value).ToArray()));
        })
        .RequireAuthorization()
        .WithName("Me")
        .Produces<MeResponse>()
        .Produces(StatusCodes.Status401Unauthorized);

        return endpoints;
    }

    private static IResult RefreshTokenRequired() =>
        Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["refresh_token"] = ["Refresh token is required."]
        });
}
