using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace QuotesApi.DTOs;

/// <summary>Refresh token supplied to rotate or revoke a token family.</summary>
public sealed record RefreshTokenRequest
{
    [Required, MaxLength(128)]
    [JsonPropertyName("refresh_token")]
    public required string RefreshToken { get; init; }
}
