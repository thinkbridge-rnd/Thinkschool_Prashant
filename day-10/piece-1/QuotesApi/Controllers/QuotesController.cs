using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Controllers;

[ApiController]
[Route("api/quotes")]
public class QuotesController : ControllerBase
{
    private readonly QuotesDbContext _db;

    public QuotesController(QuotesDbContext db)
    {
        _db = db;
    }

    // READ ONLY -> AsNoTracking.
    // We only send the data back as JSON, we never change it, so tracking is wasted work.
    [HttpGet]
    public async Task<List<Quote>> GetAll([FromQuery] int take = 100)
    {
        return await _db.Quotes
            .AsNoTracking()
            .OrderBy(q => q.Id)
            .Take(take)
            .ToListAsync();
    }

    // READ ONLY -> AsNoTracking.
    [HttpGet("{id:int}")]
    public async Task<ActionResult<Quote>> GetById(int id)
    {
        var quote = await _db.Quotes.AsNoTracking().FirstOrDefaultAsync(q => q.Id == id);
        return quote is null ? NotFound() : quote;
    }

    // UPDATE -> keep TRACKING (do NOT use AsNoTracking here).
    // The change tracker sees that Text changed and SaveChanges writes the UPDATE.
    // With AsNoTracking, SaveChanges would save nothing.
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateText(int id, [FromBody] string text)
    {
        var quote = await _db.Quotes.FirstOrDefaultAsync(q => q.Id == id);
        if (quote is null) return NotFound();

        quote.Text = text;
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
