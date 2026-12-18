namespace QuotesApi.Auth;

/// <summary>
/// Our OWN, stable vocabulary of permissions. Policies are written against these,
/// never against identity-provider specifics (Entra's "scp"/"roles", etc.).
/// Each authentication scheme is responsible for translating its token into these.
/// </summary>
public static class Permissions
{
    // Claim type that carries one permission per claim.
    public const string ClaimType = "scope";

    public const string QuotesRead = "quotes.read";
    public const string QuotesWrite = "quotes.write";
    public const string QuotesAdmin = "quotes.admin";
}

public static class Policies
{
    public const string CanWriteQuotes = "can-write-quotes";
    public const string CanDeleteQuote = "can-delete-quote";
}
