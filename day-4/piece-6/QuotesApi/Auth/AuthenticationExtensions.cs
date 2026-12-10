using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Auth;

public static class AuthenticationExtensions
{

    public static IServiceCollection AddApiAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = JwtOptions.LoadAndValidate(configuration);        // throws at startup if misconfigured
        var entra = EntraIdOptions.LoadAndValidate(configuration);  // null when Entra is not configured

        services.AddSingleton(jwt);
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<RefreshTokenService>(); // scoped: uses the per-request DbContext
        services.AddSingleton<CallerIdentity>();

        var authentication = services.AddAuthentication(AuthSchemes.Selector)
            .AddPolicyScheme(AuthSchemes.Selector, "Local JWT or Entra ID", options =>
            {
                // Applies to authenticate, challenge and forbid alike.
                options.ForwardDefaultSelector = context => AuthSchemes.SelectScheme(context, entra);
            })
            .AddJwtBearer(AuthSchemes.LocalJwt, options =>
            {
                // Keep claim names as issued ("sub", "email") instead of mapping
                // them to long WS-Federation URIs.
                options.MapInboundClaims = false;
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        await ScopeClaims.ExpandAsync(context);
                        await RejectIfSessionRevokedAsync(context);
                    }
                };

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(jwt.SigningKeyBytes),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    // Default is 5 minutes of grace; zero makes "expired" mean expired.
                    ClockSkew = TimeSpan.Zero
                };
            });

        if (entra is not null)
        {
            authentication.AddJwtBearer(AuthSchemes.EntraId, options =>
            {
                // Signing keys (RS256, rotated by Microsoft) are fetched and cached from
                // {Authority}/.well-known/openid-configuration. No secret is needed.
                options.Authority = entra.Authority;
                options.MapInboundClaims = false;
                options.Events = new JwtBearerEvents { OnTokenValidated = ScopeClaims.ExpandAsync };

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuers = entra.ValidIssuers,
                    ValidateAudience = true,
                    ValidAudiences = entra.ValidAudiences,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    NameClaimType = "name",
                    RoleClaimType = "roles"
                };
            });
        }

        return services;
    }

    /// <summary>
    /// A local access token carries its session ("sid" = refresh-token family). If that session was
    /// revoked (logout, or refresh-token reuse), the token is rejected with 401 even before it expires.
    /// A token with no valid sid could never be revoked, so it is rejected too (fail closed):
    /// the API always adds sid at login and refresh.
    /// </summary>
    private static async Task RejectIfSessionRevokedAsync(TokenValidatedContext context)
    {
        var sid = context.Principal?.FindFirst(JwtTokenService.SessionIdClaim)?.Value;
        if (!Guid.TryParse(sid, out var sessionId))
        {
            context.Fail("The token has no session.");
            return;
        }

        var sessions = context.HttpContext.RequestServices.GetRequiredService<RefreshTokenService>();
        if (!await sessions.IsSessionActiveAsync(sessionId, context.HttpContext.RequestAborted))
            context.Fail("The session has been revoked.");
    }
}
