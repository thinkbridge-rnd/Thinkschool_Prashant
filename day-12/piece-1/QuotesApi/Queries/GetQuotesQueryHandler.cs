using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.DTOs;

namespace QuotesApi.Queries;

public class GetQuotesQueryHandler
    : IRequestHandler<GetQuotesQuery, List<QuoteReadModel>>
{
    private readonly QuotesDbContext _context;

    public GetQuotesQueryHandler(QuotesDbContext context)
    {
        _context = context;
    }

    public async Task<List<QuoteReadModel>> Handle(
        GetQuotesQuery request,
        CancellationToken cancellationToken)
    {
        return await _context.Quotes
            .AsNoTracking()
            .OrderByDescending(q => q.CreatedAt)
            .Select(q => new QuoteReadModel(
                q.Id,
                q.Text,
                q.AuthorId,
                q.Author.Name,
                q.CreatedAt
            ))
            .ToListAsync(cancellationToken);
    }
}