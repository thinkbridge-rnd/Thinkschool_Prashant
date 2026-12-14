using Microsoft.Extensions.Configuration.Json;

namespace QuotesApi.Infrastructure;

/// <summary>
/// Enforces "secrets never go in appsettings.json". appsettings*.json files are committed and copied
/// into every build and container image, so a secret there is a leaked secret. At startup this checks
/// each appsettings*.json file on its own (even when another source overrides the value, the secret
/// would still be sitting in the file) and stops the app with the keys to move.
/// User secrets (secrets.json, outside the repository) are also JSON files, but are not checked.
/// </summary>
public static class ConfigurationSecretsGuard
{
    /// <summary>Keys whose value is a secret.</summary>
    private static readonly string[] SecretKeys =
    [
        "Jwt:SigningKey",
        "SeedUser:Password",
        Telemetry.ConnectionStringKey, // AzureMonitor:ConnectionString
        Telemetry.StandardConnectionStringVariable // APPLICATIONINSIGHTS_CONNECTION_STRING (Day 5 Piece 5)
    ];

    /// <summary>Connection strings are fine in appsettings (Trusted_Connection), unless they carry a password.</summary>
    private static readonly string[] PasswordMarkers = ["password=", "pwd="];

    public static void EnsureNoSecretsInAppSettings(IConfigurationRoot configuration)
    {
        var problems = new List<string>();

        foreach (var provider in configuration.Providers.OfType<JsonConfigurationProvider>())
        {
            var file = provider.Source.Path;
            if (file is null || !Path.GetFileName(file).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var key in SecretKeys)
            {
                if (provider.TryGet(key, out var value) && !string.IsNullOrWhiteSpace(value))
                    problems.Add($"{key} is set in {file}");
            }

            foreach (var key in provider.GetChildKeys([], "ConnectionStrings").Distinct())
            {
                var fullKey = $"ConnectionStrings:{key}";
                if (provider.TryGet(fullKey, out var value)
                    && value is not null
                    && PasswordMarkers.Any(marker => value.Contains(marker, StringComparison.OrdinalIgnoreCase)))
                    problems.Add($"{fullKey} in {file} contains a password");
            }
        }

        if (problems.Count > 0)
            throw new InvalidOperationException(
                "Secrets must not be in appsettings files: " + string.Join("; ", problems) + ". " +
                "Remove them from the file. Local development: dotnet user-secrets set \"<key>\" \"<value>\". " +
                "Production: an environment variable holding a Key Vault reference, e.g. " +
                "Jwt__SigningKey=@Microsoft.KeyVault(VaultName=<vault>;SecretName=Jwt--SigningKey).");
    }
}
