using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using QuotesApi.Auth;

namespace Quotes.Tests.Unit.Auth;

/// <summary>Builds IConfiguration and options the way appsettings would, for the auth tests.</summary>
internal static class TestConfig
{
    public const string Issuer = "quotes-api";
    public const string Audience = "quotes-clients";
    public const string TenantId = "11111111-1111-1111-1111-111111111111";
    public const string ClientId = "22222222-2222-2222-2222-222222222222";

    public static string NewSigningKey(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>A valid Jwt section; each entry in overrides replaces or removes (null) one key.</summary>
    public static IConfiguration Build(params (string Key, string? Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = Issuer,
            ["Jwt:Audience"] = Audience,
            ["Jwt:SigningKey"] = NewSigningKey(),
        };
        foreach (var (key, value) in overrides)
            values[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    public static IConfiguration WithEntra(params (string Key, string? Value)[] overrides) =>
        Build([("EntraId:TenantId", TenantId), ("EntraId:ClientId", ClientId), .. overrides]);

    public static JwtOptions Jwt(params string[] adminEmails) => new()
    {
        Issuer = Issuer,
        Audience = Audience,
        SigningKey = NewSigningKey(),
        AdminEmails = adminEmails
    };

    public static EntraIdOptions Entra() => EntraIdOptions.LoadAndValidate(WithEntra())!;
}
