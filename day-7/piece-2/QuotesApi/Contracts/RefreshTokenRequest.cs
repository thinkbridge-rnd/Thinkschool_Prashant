using System.Text.Json.Serialization;

namespace QuotesApi.Contracts;

/// <summary>Body of POST /api/auth/refresh and POST /api/auth/logout.</summary>
public sealed record RefreshTokenRequest(
    [property: JsonPropertyName("refresh_token")] string? RefreshToken);
