namespace QuotesApi.Infrastructure;

/// <summary>
/// The "KeyVault" section. Not a secret: only the vault's address. Set it in user secrets (development)
/// or the environment variable KeyVault__Uri (Azure). Empty: no Key Vault provider is added.
/// <para>
/// Read with <c>Get&lt;KeyVaultOptions&gt;()</c> in Program.cs, not IOptions: it is needed while the
/// configuration itself is still being built, before the service container exists.
/// </para>
/// </summary>
public sealed record KeyVaultOptions
{
    public const string SectionName = "KeyVault";

    /// <summary>For example https://key-vault-pg.vault.azure.net/</summary>
    public string? Uri { get; init; }
}
