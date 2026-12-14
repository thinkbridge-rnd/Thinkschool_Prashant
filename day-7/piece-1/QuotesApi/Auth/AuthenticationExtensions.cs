using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Infrastructure;

namespace QuotesApi.Auth;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddApiAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Options pattern: each section is bound to a typed record and validated by its validator.
        // ValidateOnStart: a missing or weak setting stops the app at startup, with every problem
        // listed, instead of failing on the first request that needs it.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        // Jwt settings reload live (lifetimes, AdminEmails): a bad edit keeps the last valid values
        // instead of failing every login.
        services.AddSingleton<IOptionsFactory<JwtOptions>, LastKnownGoodOptionsFactory<JwtOptions>>();

        services.AddOptions<EntraIdOptions>()
            .Bind(configuration.GetSection(EntraIdOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EntraIdOptions>, EntraIdOptionsValidator>();

        // Which authentication schemes exist must be decided now, while services are registered and
        // before any IOptions can be resolved. This yes/no is the only value read from configuration
        // directly; the schemes' settings come from IOptions<T> below.
        var entraEnabled = configuration.GetSection(EntraIdOptions.SectionName).Get<EntraIdOptions>()?.Enabled == true;

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<RefreshTokenService>(); // scoped: uses the per-request DbContext
        services.AddSingleton<CallerIdentity>();

        var authentication = services.AddAuthentication(AuthSchemes.Selector)
            .AddPolicyScheme(AuthSchemes.Selector, "Local JWT or Entra ID", options =>
            {
                // Applies to authenticate, challenge and forbid alike.
                options.ForwardDefaultSelector = context => AuthSchemes.SelectScheme(
                    context,
                    entraEnabled
                        ? context.RequestServices.GetRequiredService<IOptions<EntraIdOptions>>().Value
                        : null);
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
            });

        // The validation settings come from IOptions<JwtOptions>: read once, when the scheme is first
        // used. Issuer, Audience and SigningKey therefore take effect on restart, which is also what
        // JwtTokenService does for them, so minting and validating always use the same key.
        services.AddOptions<JwtBearerOptions>(AuthSchemes.LocalJwt)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.TokenValidationParameters = new TokenValidationParameters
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

        if (entraEnabled)
        {
            authentication.AddJwtBearer(AuthSchemes.EntraId, options =>
            {
                options.MapInboundClaims = false;
                options.Events = new JwtBearerEvents { OnTokenValidated = ScopeClaims.ExpandAsync };
            });

            // Day 5 Piece 6: the metadata/JWKS download is the API's one outbound HTTP call, so it goes
            // through a resilient HttpClient (retry + circuit breaker + timeouts, see HttpResilienceExtensions).
            services.AddHttpResilienceOptions(configuration);
            services.AddResilientHttpClient(HttpClientNames.EntraIdMetadata);

            services.AddOptions<JwtBearerOptions>(AuthSchemes.EntraId)
                .Configure<IOptions<EntraIdOptions>, IHttpClientFactory>((bearer, entraOptions, httpClients) =>
                {
                    var entra = entraOptions.Value;
                    // Signing keys (RS256, rotated by Microsoft) are fetched and cached from
                    // {Authority}/.well-known/openid-configuration. No secret is needed.
                    bearer.Authority = entra.Authority;
                    // Backchannel = the HttpClient used for that download. Left null, JwtBearer creates a
                    // plain HttpClient of its own (no retries, 60 s timeout). Set here, before JwtBearer's
                    // PostConfigure builds its ConfigurationManager, so the manager uses this client.
                    bearer.Backchannel = httpClients.CreateClient(HttpClientNames.EntraIdMetadata);
                    bearer.TokenValidationParameters = new TokenValidationParameters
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
