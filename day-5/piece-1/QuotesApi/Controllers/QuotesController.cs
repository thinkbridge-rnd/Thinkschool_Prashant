using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Auth;
using QuotesApi.DTOs;
using QuotesApi.Services;

namespace QuotesApi.Controllers;

/// <summary>
/// Quotes: public to read; writing needs quotes.write; deleting needs quotes.write AND (owner OR moderator).
/// HTTP concerns only (input checks, status codes); the use cases live in IQuoteService.
/// </summary>
[ApiController]
[Route("api/quotes")]
[Tags("Quotes")]
public sealed class QuotesController(IQuoteService quotes, CallerIdentity callers) : ApiControllerBase
{
    [HttpGet(Name = "GetQuotes")]
    [AllowAnonymous]
    [ProducesResponseType<PagedQuotesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetPage(
        [FromQuery] int? page, [FromQuery] int? size, CancellationToken cancellationToken)
    {
        // DAY 5: Intentional delay for performance diagnosis.
        //Thread.Sleep(1500);

        var currentPage = page ?? 1;
        var pageSize = size ?? 10;
        var errors = new Dictionary<string, string[]>();

        if (currentPage < 1)
            errors["page"] = ["Page must be greater than or equal to 1."];

        if (pageSize < 1 || pageSize > 100)
            errors["size"] = ["Size must be between 1 and 100."];

        if (errors.Count > 0)
            return ValidationFailed(errors);

        return Ok(await quotes.GetPageAsync(currentPage, pageSize, cancellationToken));
    }

    [HttpPost(Name = "CreateQuote")]
    [Authorize(Policy = Policies.CanEditQuotes)]
    [ProducesResponseType<QuoteResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Create(
        CreateQuoteRequest request, CancellationToken cancellationToken)
    {
        var ownerId = callers.GetOwnerId(User);

        if (ownerId is null)
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Quotes can only be created on behalf of a user.");

        var result = await quotes.CreateAsync(request, ownerId, cancellationToken);

        if (!result.IsSuccess)
            return ValidationFailed(result.Errors
                .GroupBy(e => e.Field)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));

        var created = result.Value!;
        return Created($"/api/quotes/{created.Id}", created);
    }

    [HttpGet("{id:int}", Name = "GetQuoteById")]
    [AllowAnonymous]
    [ProducesResponseType<QuoteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken)
    {
        if (id <= 0)
            return InvalidId();

        var quote = await quotes.GetByIdAsync(id, cancellationToken);
        return quote is null ? NotFound() : Ok(quote);
    }

    [HttpDelete("{id:int}", Name = "DeleteQuote")]
    [Authorize(Policy = Policies.CanDeleteQuote)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        if (id <= 0)
            return InvalidId();

        return await quotes.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    }

    private IActionResult InvalidId() =>
        ValidationFailed(new Dictionary<string, string[]>
        {
            ["id"] = ["ID must be greater than zero."]
        });
}
