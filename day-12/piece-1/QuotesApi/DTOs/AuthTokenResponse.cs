using System.Text.Json.Serialization;

namespace QuotesApi.DTOs;

/// <summary>Access and refresh tokens returned after successful authentication.</summary>
public sealed record AuthTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);
