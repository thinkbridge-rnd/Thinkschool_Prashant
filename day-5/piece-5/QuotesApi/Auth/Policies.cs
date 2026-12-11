namespace QuotesApi.Auth;


// Authorization policy names. Endpoints ask for a policy ("can they edit quotes?"), never for a
// scope or role directly, so the rule behind a name can change in one place (Program.cs).

public static class Policies
{
    /// <summary>May create quotes: the token carries the quotes.write scope.</summary>
    public const string CanEditQuotes = "can-edit-quotes";

    
    // May delete this quote: quotes.write scope, and the caller owns the quote or is a moderator
    // (QuoteOwnerRequirement).
    public const string CanDeleteQuote = "can-delete-quote";
}


// Delegated permissions, carried as "scope" claims (one claim per value, see ScopeClaims).
// Local tokens get them from JwtTokenService; Entra tokens from scopes defined under
// "Expose an API" in the app registration.
public static class Scopes
{
    public const string ClaimType = "scope";
    public const string QuotesWrite = "quotes.write";
}
// Roles are facts about the user, carried as "roles" claims. Local tokens: emails in Jwt:AdminEmails.
// Entra tokens: an app role assigned to the user (Enterprise applications → Users and groups).
// Only policies and handlers read them; endpoints never do.
public static class Roles
{
    public const string ClaimType = "roles";
    public const string QuotesAdmin = "Quotes.Admin";
}
