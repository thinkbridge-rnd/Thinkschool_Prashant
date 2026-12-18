using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;
using QuotesApi.Data;
using QuotesApi.DTOs;
using QuotesApi.Models;
using QuotesApi.Telemetry;

namespace QuotesApi.Services;

public sealed class AuthService(
    QuotesDbContext dbContext,
    IOptions<JwtOptions> jwtOptions,
    IClock clock,
    ILogger<AuthService> logger) : IAuthService
{
    // IOptions (not IOptionsSnapshot): the signing key and lifetime used to ISSUE tokens must match what the
    // JwtBearer handler uses to VALIDATE them, and that handler reads its options once at startup.
    private readonly JwtOptions jwtSettings = jwtOptions.Value;

    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    public async Task<Guid?> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var userId = Guid.NewGuid();
        string passwordHash;
        // BCrypt at work factor 12 is deliberately slow (hundreds of ms of CPU). It isn't a DB or HTTP call,
        // so automatic instrumentation can't see it; without this span it shows up as unexplained time.
        using (var activity = AppTelemetry.Source.StartActivity("auth.hash-password"))
        {
            activity?.SetTag("user.id", userId);
            passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: 12);
        }

        var user = new User
        {
            Id = userId,
            Email = NormalizeEmail(request.Email),
            PasswordHash = passwordHash
        };

        dbContext.Users.Add(user);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Registered user {UserId}", user.Id);
            return user.Id;
        }
        catch (DbUpdateException exception)
            // 2601 = duplicate key in a unique INDEX, 2627 = violation of a UNIQUE/PRIMARY KEY constraint
            when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // The email is personal data, so it is deliberately NOT logged.
            logger.LogInformation("Registration rejected: the email address is already in use");
            return null;
        }
    }

    public async Task<AuthTokenResponse?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        if (Encoding.UTF8.GetByteCount(request.Password) > 72)
        {
            logger.LogWarning("Login failed: the password is longer than 72 bytes");
            return null;
        }

        var normalizedEmail = NormalizeEmail(request.Email);
        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(
                existingUser => existingUser.Email == normalizedEmail,
                cancellationToken);

        var passwordValid = false;
        if (user is not null)
        {
            using var activity = AppTelemetry.Source.StartActivity("auth.verify-password");
            activity?.SetTag("user.id", user.Id);
            passwordValid = BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash);
            activity?.SetTag("auth.password_valid", passwordValid);
        }

        if (user is null || !passwordValid)
        {
            // Same message for "unknown email" and "wrong password", and no email in the log.
            logger.LogWarning("Login failed: invalid credentials");
            return null;
        }

        var now = clock.UtcNow;
        var (rawToken, storedToken) = CreateRefreshToken(
            user.Id,
            Guid.NewGuid(),
            now);

        dbContext.RefreshTokens.Add(storedToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("User {UserId} logged in", user.Id);
        return CreateTokenResponse(user, rawToken, now);
    }

    public async Task<AuthTokenResponse?> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return null;
        }

        var tokenHash = HashRefreshToken(refreshToken);
        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var storedToken = await dbContext.RefreshTokens
            .SingleOrDefaultAsync(
                token => token.TokenHash == tokenHash, //check current refresh token with existing token
                cancellationToken);
        if (storedToken is null) //means new refresh token
        {
            await transaction.CommitAsync(cancellationToken); 
            return null;
        }

        //founded refresh token in DB so reuse detected, revoke its entire family
        var now = clock.UtcNow;
        if (storedToken.RevokedAt.HasValue)
        {
            var reuseDetected = await RevokeReusedFamilyAsync( 
                storedToken,
                now,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (reuseDetected)
            {
                LogRefreshTokenReuse(storedToken);
            }

            return null;
        }

        if (storedToken.ExpiresAt <= now)
        {
            await dbContext.RefreshTokens
                .Where(token =>
                    token.TokenHash == tokenHash
                    && token.RevokedAt == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(token => token.RevokedAt, now),
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(
                existingUser => existingUser.Id == storedToken.UserId,
                cancellationToken);
        if (user is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var (newRawToken, newStoredToken) = CreateRefreshToken(
            storedToken.UserId,
            storedToken.FamilyId,
            now);
        var updatedCount = await dbContext.RefreshTokens
            .Where(token =>
                token.TokenHash == tokenHash
                && token.RevokedAt == null
                && token.ExpiresAt > now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAt, now)
                    .SetProperty(
                        token => token.ReplacedByTokenHash,
                        newStoredToken.TokenHash),
                cancellationToken);

        if (updatedCount == 0)
        {
            await dbContext.Entry(storedToken).ReloadAsync(cancellationToken);
            var reuseDetected = await RevokeReusedFamilyAsync(
                storedToken,
                now,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (reuseDetected)
            {
                LogRefreshTokenReuse(storedToken);
            }

            return null;
        }

        dbContext.RefreshTokens.Add(newStoredToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreateTokenResponse(user, newRawToken, now);
    }

    public async Task LogoutAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var tokenHash = HashRefreshToken(refreshToken);
        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var storedToken = await dbContext.RefreshTokens
            .SingleOrDefaultAsync(
                token => token.TokenHash == tokenHash,
                cancellationToken);
        if (storedToken is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (!storedToken.RevokedAt.HasValue)
        {
            var now = clock.UtcNow;
            var updatedCount = await dbContext.RefreshTokens
                .Where(token =>
                    token.TokenHash == tokenHash
                    && token.RevokedAt == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        token => token.RevokedAt,
                        now),
                    cancellationToken);

            if (updatedCount == 0)
            {
                await dbContext.Entry(storedToken).ReloadAsync(cancellationToken);
            }
        }

        var reuseDetected = await RevokeReusedFamilyAsync(
            storedToken,
            clock.UtcNow,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (reuseDetected)
        {
            LogRefreshTokenReuse(storedToken);
        }
    }

    private async Task<bool> RevokeReusedFamilyAsync(
        RefreshToken storedToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!storedToken.RevokedAt.HasValue
            || storedToken.ReplacedByTokenHash is null)
        {
            return false;
        }

        await dbContext.RefreshTokens
            .Where(token =>
                token.FamilyId == storedToken.FamilyId
                && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAt, now),
                cancellationToken);

        return true;
    }

    private void LogRefreshTokenReuse(RefreshToken storedToken)
    {
        logger.LogWarning(
            "SECURITY EVENT: refresh-token reuse detected for user {UserId} in family {FamilyId}; the family was revoked.",
            storedToken.UserId,
            storedToken.FamilyId);
    }

    private AuthTokenResponse CreateTokenResponse(
        User user,
        string rawRefreshToken,
        DateTimeOffset now)
    {
        // Every registered user may read and write quotes; admin is not grantable locally.
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(Permissions.ClaimType, Permissions.QuotesRead),
            new Claim(Permissions.ClaimType, Permissions.QuotesWrite)
        };
        var signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(jwtSettings.GetSigningKeyBytes()),
            SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(
            issuer: jwtSettings.Issuer,
            audience: jwtSettings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: now.Add(jwtSettings.AccessTokenLifetime).UtcDateTime,
            signingCredentials: signingCredentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwt);

        return new AuthTokenResponse(
            accessToken,
            rawRefreshToken,
            (int)jwtSettings.AccessTokenLifetime.TotalSeconds);
    }

    private static (string RawToken, RefreshToken StoredToken)
        CreateRefreshToken(Guid userId, Guid familyId, DateTimeOffset now)
    {
        var rawToken = WebEncoders.Base64UrlEncode(
            RandomNumberGenerator.GetBytes(64));
        var storedToken = new RefreshToken
        {
            TokenHash = HashRefreshToken(rawToken),
            UserId = userId,
            FamilyId = familyId,
            ExpiresAt = now.Add(RefreshTokenLifetime)
        };

        return (rawToken, storedToken);
    }

    private static string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    private static string NormalizeEmail(string email) =>
        email.Trim().ToLowerInvariant();
}
