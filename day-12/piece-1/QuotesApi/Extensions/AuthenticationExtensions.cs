using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Auth;

namespace QuotesApi.Extensions;

public static class AuthenticationExtensions
{
    // The scheme that endpoints actually "see" as the default. It validates nothing itself;
    // it only decides which real scheme handles the request.
    public const string SmartScheme = "Smart";

    public static IServiceCollection AddApiAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Bind typed options. ValidateOnStart makes a bad/missing value (e.g. no signing key) stop the app at
        // startup rather than on the first request. Precedence of sources is the host default:
        // appsettings.json < appsettings.{Env}.json < user-secrets (Development) < environment variables.
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<EntraOptions>, EntraOptionsValidator>();
        services.AddOptions<EntraOptions>()
            .Bind(configuration.GetSection(EntraOptions.SectionName))
            .ValidateOnStart();

        // Whether the Entra scheme EXISTS is a startup-time decision (schemes can't be added later).
        var entraEnabled = configuration.GetSection(EntraOptions.SectionName)
            .Get<EntraOptions>()?.IsConfigured == true;

        var auth = services.AddAuthentication(options =>
        {
            options.DefaultScheme = SmartScheme;
            options.DefaultChallengeScheme = SmartScheme;
        });

        // 1) Scheme for our own tokens (HS256, symmetric key) - unchanged from before.
        // The scheme is registered empty and configured below from IOptions<JwtOptions>: the handler's
        // options are built lazily, by which time the validated typed options are available from DI.
        auth.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, _ => { });
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtAccessor) =>
        {
            var jwt = jwtAccessor.Value;

            // Keep raw claim names ("sub", "scope") instead of the legacy long URIs,
            // so policies and GetUserId() see the same names on both schemes.
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Audience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(jwt.GetSigningKeyBytes()),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.Zero
            };
        });

        // 2) Scheme for Entra tokens (RS256, asymmetric). Only registered when configured.
        if (entraEnabled)
        {
            services.AddEntraHttpClient(); // retry + circuit breaker + timeout for calls to Entra
            auth.AddJwtBearer(EntraOptions.Scheme, _ => { });
            services.AddOptions<JwtBearerOptions>(EntraOptions.Scheme)
                .Configure<IOptions<EntraOptions>, IHttpClientFactory>((options, entraAccessor, httpFactory) =>
            {
                var entra = entraAccessor.Value;

                // The handler's only outbound calls (OpenID metadata + signing keys) now go through the
                // resilient client instead of its default plain HttpClient.
                options.Backchannel = httpFactory.CreateClient(ResilienceExtensions.EntraClientName);

                // Authority => the handler downloads {Authority}/.well-known/openid-configuration
                // and the JWKS (public keys), caches them and rotates them automatically.
                options.Authority = entra.Authority;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuers = entra.ValidIssuers,
                    ValidateAudience = true,
                    ValidAudiences = entra.ValidAudiences,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ClockSkew = TimeSpan.FromMinutes(1) // Entra and our clock are not perfectly in sync
                };

                // Signature/issuer/audience say "this token is for our API". They do NOT say
                // "the user consented to this specific permission". That is the `scp` claim.
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        // Depending on claim mapping, `scp` may appear under either name.
                        var scopeClaim = context.Principal?.FindFirst("scp")
                            ?? context.Principal?.FindFirst(
                                "http://schemas.microsoft.com/identity/claims/scope");

                        var scopes = scopeClaim?.Value
                            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            ?? [];

                        if (!scopes.Contains(entra.RequiredScope, StringComparer.Ordinal))
                        {
                            context.Fail($"Missing required scope '{entra.RequiredScope}'.");
                            return Task.CompletedTask;
                        }

                        // Translate Entra's vocabulary into OUR permissions, so policies never
                        // depend on the identity provider. The consented delegated scope
                        // grants read+write; the Entra app role "Quotes.Admin" grants admin.
                        if (context.Principal?.Identity is ClaimsIdentity identity)
                        {
                            identity.AddClaim(new Claim(Permissions.ClaimType, Permissions.QuotesRead));
                            identity.AddClaim(new Claim(Permissions.ClaimType, Permissions.QuotesWrite));

                            if (identity.HasClaim("roles", "Quotes.Admin"))
                            {
                                identity.AddClaim(new Claim(Permissions.ClaimType, Permissions.QuotesAdmin));
                            }
                        }

                        return Task.CompletedTask;
                    }
                };
            });
        }

        // 3) The router.
        auth.AddPolicyScheme(SmartScheme, SmartScheme, options => //scheme that choses either JWT or Entra
        {
            options.ForwardDefaultSelector = context =>
            {
                var header = context.Request.Headers.Authorization.ToString();
                if (entraEnabled //got the entra ID
                    && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    var entra = context.RequestServices.GetRequiredService<IOptions<EntraOptions>>().Value;
                    var token = header["Bearer ".Length..].Trim();
                    var handler = new JsonWebTokenHandler();

                    // CanReadToken + ReadJsonWebToken only DECODE; nothing is trusted here.
                    if (handler.CanReadToken(token)
                        && entra.ValidIssuers.Contains(handler.ReadJsonWebToken(token).Issuer))
                    {
                        return EntraOptions.Scheme;
                    }
                }

                // Default: local JWT. Anything unknown/garbage fails validation there -> 401.
                return JwtBearerDefaults.AuthenticationScheme;
            };
        });

        services.AddApiAuthorization();
        return services;
    }
}
