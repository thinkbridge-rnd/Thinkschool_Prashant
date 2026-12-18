
using System.ComponentModel.DataAnnotations;
using QuotesApi.Models;

namespace QuotesApi.DTOs;

public class CreateQuoteRequest
{
    [Required(ErrorMessage = "Author is required.")]
    [StringLength(Quote.AuthorMaxLength, MinimumLength = Quote.AuthorMinLength)]
    public string Author { get; set; } = string.Empty;

    [Required(ErrorMessage = "Quote text is required.")]
    [StringLength(Quote.TextMaxLength, MinimumLength = Quote.TextMinLength)]
    public string Text { get; set; } = string.Empty;
}
