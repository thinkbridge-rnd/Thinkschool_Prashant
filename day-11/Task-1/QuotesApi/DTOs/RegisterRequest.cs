using System.ComponentModel.DataAnnotations;

namespace QuotesApi.DTOs;

/// <summary>Credentials used to create a Quotes API account.</summary>
public sealed record RegisterRequest
{
    [Required, EmailAddress, MaxLength(254)]
    public required string Email { get; init; }

    [Required, MinLength(5), MaxLength(72)]
    public required string Password { get; init; }
}
