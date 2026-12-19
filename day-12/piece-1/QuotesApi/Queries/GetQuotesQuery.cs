using MediatR;
using QuotesApi.DTOs;

namespace QuotesApi.Queries;

public record GetQuotesQuery
    : IRequest<List<QuoteReadModel>>;