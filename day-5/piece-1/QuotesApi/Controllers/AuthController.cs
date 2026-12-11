using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using QuotesApi.Auth;
using QuotesApi.DTOs;
using QuotesApi.Services;

namespace QuotesApi.Controllers;

/// <summary>Local sign-in (login, refresh, logout) and "who am I".</summary>
[ApiController]
[Route("api/auth")]
[Tags("Auth")]
public sealed class AuthController(IAuthService auth) : ApiControllerBase
{
    [HttpPost("login", Name = "Login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return ValidationFailed(new Dictionary<string, string[]>
            {
                ["credentials"] = ["Email and password are required."]
            });

        var response = await auth.LoginAsync(request.Email, request.Password, cancellationToken);
        return response is null
            ? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.")
            : Ok(response);
    }

    [HttpPost("refresh", Name = "RefreshToken")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return RefreshTokenRequired();

        // One message for every failure (unknown, expired, revoked, reused).
        var response = await auth.RefreshAsync(request.RefreshToken, cancellationToken);
        return response is null
            ? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid or expired refresh token.")
            : Ok(response);
    }

    [HttpPost("logout", Name = "Logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Logout(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return RefreshTokenRequired();

        // Always 204, even for unknown or already-revoked tokens: the response
        // must not reveal whether a token exists.
        await auth.LogoutAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    /// <summary>Who is calling, and which identity provider vouched for them.</summary>
    [HttpGet("me", Name = "Me")]
    [Authorize]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Me([FromServices] JwtOptions jwt, [FromServices] CallerIdentity callers)
    {
        var issuer = User.FindFirstValue(JwtRegisteredClaimNames.Iss);
        var isLocal = string.Equals(issuer, jwt.Issuer, StringComparison.Ordinal);

        return Ok(new MeResponse(
            Scheme: isLocal ? AuthSchemes.LocalJwt : AuthSchemes.EntraId,
            Issuer: issuer,
            Subject: User.FindFirstValue(JwtRegisteredClaimNames.Sub),
            // Entra: "oid" is the user's stable ID across apps; "sub" is per app.
            ObjectId: User.FindFirstValue("oid"),
            Name: User.FindFirstValue("name"),
            Email: User.FindFirstValue(JwtRegisteredClaimNames.Email)
                ?? User.FindFirstValue("preferred_username"),
            OwnerId: callers.GetOwnerId(User),
            Scopes: User.FindAll(Scopes.ClaimType).Select(c => c.Value).ToArray(),
            Roles: User.FindAll(Roles.ClaimType).Select(c => c.Value).ToArray()));
    }

    private IActionResult RefreshTokenRequired() =>
        ValidationFailed(new Dictionary<string, string[]>
        {
            ["refresh_token"] = ["Refresh token is required."]
        });
}
