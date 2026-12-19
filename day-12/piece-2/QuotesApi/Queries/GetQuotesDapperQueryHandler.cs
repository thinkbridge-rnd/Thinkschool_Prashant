
using System.Data;
using Dapper;
using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.DTOs;

namespace QuotesApi.Queries;

public class GetQuotesDapperQueryHandler
    : IRequestHandler<GetQuotesDapperQuery, List<QuoteReadModel>>
{
    private readonly QuotesDbContext _context;
    private readonly ILogger<GetQuotesDapperQueryHandler> _logger;

    public GetQuotesDapperQueryHandler(
        QuotesDbContext context,
        ILogger<GetQuotesDapperQueryHandler> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<List<QuoteReadModel>> Handle(
        GetQuotesDapperQuery request,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                q.Id,
                q.Text,
                q.AuthorId,
                a.Name AS AuthorName,
                q.CreatedAt
            FROM Quotes AS q
            INNER JOIN Authors AS a
                ON q.AuthorId = a.Id
            ORDER BY q.CreatedAt DESC;
            """;

        var connection = _context.Database.GetDbConnection();

        var shouldCloseConnection =
            connection.State == ConnectionState.Closed;

        try
        {
            if (shouldCloseConnection)
            {
                await connection.OpenAsync(cancellationToken);
            }

            var command = new CommandDefinition(
                commandText: sql,
                cancellationToken: cancellationToken);

            var result = await connection.QueryAsync<QuoteReadModel>(
                command);

            var quotes = result.AsList();

            _logger.LogInformation(
                "Dapper returned {QuoteCount} quotes",
                quotes.Count);

            return quotes;
        }
        finally
        {
            if (shouldCloseConnection)
            {
                await connection.CloseAsync();
            }
        }
    }
}
