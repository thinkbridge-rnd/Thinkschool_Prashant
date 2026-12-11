using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.DTOs;
using QuotesApi.Services;

namespace QuotesApi.Controllers;

/// <summary>Authors derived from the quotes (Day 5: the endpoint used to diagnose and fix an N+1 query).</summary>
[ApiController]
[Route("api/authors")]
[Tags("Authors")]
public sealed class AuthorsController(IQuoteService quotes) : ApiControllerBase
{
    /// <summary>Every author with their number of quotes and their latest quote, ordered by name.</summary>
    [HttpGet(Name = "GetAuthorSummaries")]
    [AllowAnonymous] // derived from public quotes
    [ProducesResponseType<IReadOnlyList<AuthorSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummaries(CancellationToken cancellationToken) =>
        Ok(await quotes.GetAuthorSummariesAsync(cancellationToken));
}
