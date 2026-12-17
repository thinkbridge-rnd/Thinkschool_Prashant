// using Microsoft.AspNetCore.Mvc;
// using Microsoft.EntityFrameworkCore;
// using QuotesApi.Data;
// using QuotesApi.Models;

// namespace QuotesApi.Controllers;

// [ApiController]
// [Route("api/quotes")]
// public class QuotesController : ControllerBase
// {
//     private readonly QuotesDbContext _db;

//     public QuotesController(QuotesDbContext db)
//     {
//         _db = db;
//     }

//     // READ ONLY -> AsNoTracking.
//     // We only send the data back as JSON, we never change it, so tracking is wasted work.
//     [HttpGet]
//     public async Task<List<Quote>> GetAll([FromQuery] int take = 100)
//     {
//         return await _db.Quotes
//             .AsNoTracking()
//             .OrderBy(q => q.Id)
//             .Take(take)
//             .ToListAsync();
//     }

//     // READ ONLY -> AsNoTracking.
//     [HttpGet("{id:int}")]
//     public async Task<ActionResult<Quote>> GetById(int id)
//     {
//         var quote = await _db.Quotes.AsNoTracking().FirstOrDefaultAsync(q => q.Id == id);
//         return quote is null ? NotFound() : quote;
//     }

//     // UPDATE -> keep TRACKING (do NOT use AsNoTracking here).
//     // The change tracker sees that Text changed and SaveChanges writes the UPDATE.
//     // With AsNoTracking, SaveChanges would save nothing.
//     [HttpPut("{id:int}")]
//     public async Task<IActionResult> UpdateText(int id, [FromBody] string text)
//     {
//         var quote = await _db.Quotes.FirstOrDefaultAsync(q => q.Id == id);
//         if (quote is null) return NotFound();

//         quote.Text = text;
//         await _db.SaveChangesAsync();
//         return NoContent();
//     }
// }


// new code 


using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.DTOs;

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

    // 1. ORIGINAL QUERY: Retrieves the complete Quote entity.
    [HttpGet]
    public async Task<List<Quote>> GetAll([FromQuery] int take = 100)
    {
        return await _db.Quotes
            .AsNoTracking()
            .OrderBy(q => q.Id)
            .Take(take)
            .ToListAsync();
    }

    // 2. PROJECTION: Retrieves only the required columns.
    [HttpGet("projection")]
    public async Task<List<QuoteDto>> GetProjectedQuotes(
        [FromQuery] int take = 100)
    {
        return await _db.Quotes
            .AsNoTracking()
            .OrderBy(q => q.Id)
            .Take(take)
            .Select(q => new QuoteDto
            {
                Id = q.Id,
                Author = q.Author,
                Text = q.Text
            })
            .ToListAsync();
    }

    // 3. CLIENT-SIDE EVALUATION: Inefficient example.
    // First retrieves records, then filters them in C# memory.
    [HttpGet("client-evaluation/bad")]
    public async Task<List<QuoteDto>> ClientEvaluationBad()
    {
        var allQuotes = await _db.Quotes
            .AsNoTracking()
            .ToListAsync();

        var result = allQuotes
            .Where(q => q.Author.StartsWith("Author 1"))
            .Select(q => new QuoteDto
            {
                Id = q.Id,
                Author = q.Author,
                Text = q.Text
            })
            .ToList();

        return result;
    }

    // 4. FIXED: Filtering happens in SQL Server.
    [HttpGet("client-evaluation/fixed")]
    public async Task<List<QuoteDto>> ClientEvaluationFixed()
    {
        return await _db.Quotes
            .AsNoTracking()
            .Where(q => q.Author.StartsWith("Author 1"))
            .OrderBy(q => q.Id)
            .Select(q => new QuoteDto
            {
                Id = q.Id,
                Author = q.Author,
                Text = q.Text
            })
            .ToListAsync();
    }

    // 5. READ BY ID: No tracking required.
    [HttpGet("{id:int}")]
    public async Task<ActionResult<Quote>> GetById(int id)
    {
        var quote = await _db.Quotes
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == id);

        return quote is null ? NotFound() : quote;
    }

    // 6. UPDATE: Keep tracking enabled.
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateText(
        int id,
        [FromBody] string text)
    {
        var quote = await _db.Quotes
            .FirstOrDefaultAsync(q => q.Id == id);

        if (quote is null)
            return NotFound();

        quote.Text = text;

        await _db.SaveChangesAsync();

        return NoContent();
    }
}
