using MediatR;
using QuotesApi.DTOs;

namespace QuotesApi.Queries;

public record GetQuotesDapperQuery
    : IRequest<List<QuoteReadModel>>;