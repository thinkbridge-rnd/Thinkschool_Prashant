namespace QuotesApi.Contracts;

/// <summary>The caller as seen by the API: which scheme authenticated the token, and key claims.</summary>
public sealed record MeResponse(
    string Scheme,
    string? Issuer,
    string? Subject,
    string? ObjectId,
    string? Name,
    string? Email,
    string? OwnerId,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> Roles);
