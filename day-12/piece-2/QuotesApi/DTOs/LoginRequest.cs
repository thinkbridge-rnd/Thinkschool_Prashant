using System.ComponentModel.DataAnnotations;

namespace QuotesApi.DTOs;

/// <summary>Credentials used to sign in to the Quotes API.</summary>
public sealed record LoginRequest
{
    [Required, EmailAddress, MaxLength(254)]
    public required string Email { get; init; }

    [Required]
    public required string Password { get; init; }
}
