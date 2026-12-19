using System.ComponentModel.DataAnnotations;
using System.Text;
using QuotesApi.DTOs;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class AuthEndpointExtensions
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", async (
            RegisterRequest request,
            IAuthService authService,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = Validate(request);
            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            if (Encoding.UTF8.GetByteCount(request.Password) > 72)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["password"] = ["Password must be at most 72 UTF-8 bytes."]
                    });
            }

            var userId = await authService.RegisterAsync(
                request,
                cancellationToken);
            if (userId is null)
            {
                return Results.Conflict(
                    new { error = "An account with this email already exists." });
            }

            return Results.Created(
                $"/api/auth/register/{userId}",
                new { id = userId, email = request.Email.Trim().ToLowerInvariant() });
        })
        .WithName("RegisterUser")
        .WithSummary("Create a Quotes API account")
        .Produces(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status409Conflict)
        .ProducesValidationProblem();

        group.MapPost("/login", async (
            LoginRequest request,
            IAuthService authService,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = Validate(request);
            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            var tokens = await authService.LoginAsync(
                request,
                cancellationToken);
            return tokens is null
                ? Results.Unauthorized()
                : Results.Ok(tokens);
        })
        .WithName("Login")
        .WithSummary("Exchange email and password for a JWT access token")
        .Produces<AuthTokenResponse>()
        .Produces(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapPost("/refresh", async (
            RefreshTokenRequest request,
            IAuthService authService,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = Validate(request);
            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            var tokens = await authService.RefreshAsync(
                request.RefreshToken,
                cancellationToken);
            return tokens is null
                ? Results.Unauthorized()
                : Results.Ok(tokens);
        })
        .WithName("RefreshTokens")
        .WithSummary("Rotate a refresh token and issue a new token pair")
        .Produces<AuthTokenResponse>()
        .Produces(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapPost("/logout", async (
            RefreshTokenRequest request,
            IAuthService authService,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = Validate(request);
            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            await authService.LogoutAsync(
                request.RefreshToken,
                cancellationToken);
            return Results.NoContent();
        })
        .WithName("Logout")
        .WithSummary("Revoke a refresh token")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem();

        return app;
    }

    private static Dictionary<string, string[]> Validate<T>(T request)
        where T : class
    {
        var validationResults = new List<ValidationResult>();
        Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            validationResults,
            validateAllProperties: true);

        return validationResults
            .SelectMany(result =>
            {
                var key = result.MemberNames.FirstOrDefault() ?? "request";
                var error = result.ErrorMessage ?? "Invalid value.";
                return new[] { (key, error) };
            })
            .GroupBy(error => error.key)
            .ToDictionary(
                errors => errors.Key,
                errors => errors.Select(error => error.error).ToArray());
    }
}
