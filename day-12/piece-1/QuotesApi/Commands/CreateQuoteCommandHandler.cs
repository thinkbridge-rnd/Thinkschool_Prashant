// using MediatR;
// using Microsoft.EntityFrameworkCore;
// using QuotesApi.Data;
// using QuotesApi.Models;

// namespace QuotesApi.Commands;

// public class CreateQuoteCommandHandler
//     : IRequestHandler<CreateQuoteCommand, int>
// {
//     private readonly QuotesDbContext _context;
//     private readonly ILogger<CreateQuoteCommandHandler> _logger;

//     public CreateQuoteCommandHandler(
//         QuotesDbContext context,
//         ILogger<CreateQuoteCommandHandler> logger)
//     {
//         _context = context;
//         _logger = logger;
//     }

//     public async Task<int> Handle(
//         CreateQuoteCommand request,
//         CancellationToken cancellationToken)
//     {
//         // Validate input
//         if (string.IsNullOrWhiteSpace(request.Text))
//         {
//             throw new ArgumentException(
//                 "Quote text cannot be empty.");
//         }

//         // Check whether author exists
//         var authorExists = await _context.Authors
//             .AnyAsync(
//                 a => a.Id == request.AuthorId,
//                 cancellationToken);

//         if (!authorExists)
//         {
//             throw new ArgumentException(
//                 "Author does not exist.");
//         }

//         // Create entity
//         var quote = new Quote
//         {
//             Text = request.Text.Trim(),
//             AuthorId = request.AuthorId,
//             CreatedAt = DateTime.UtcNow
//         };

//         // Save changes
//         _context.Quotes.Add(quote);

//         await _context.SaveChangesAsync(cancellationToken);

//         _logger.LogInformation(
//             "Quote created successfully with ID {QuoteId}",
//             quote.Id);

//         return quote.Id;
//     }
// }


using MediatR;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Commands;

public class CreateQuoteCommandHandler
    : IRequestHandler<CreateQuoteCommand, QuoteCreationResult>
{
    private readonly IQuoteFactory _quoteFactory;
    private readonly IQuoteRepository _repository;
    private readonly ILogger<CreateQuoteCommandHandler> _logger;

    public CreateQuoteCommandHandler(
        IQuoteFactory quoteFactory,
        IQuoteRepository repository,
        ILogger<CreateQuoteCommandHandler> logger)
    {
        _quoteFactory = quoteFactory;
        _repository = repository;
        _logger = logger;
    }

    public async Task<QuoteCreationResult> Handle(
        CreateQuoteCommand request,
        CancellationToken cancellationToken)
    {
        // Log when the command handler starts.
        _logger.LogInformation(
            "CreateQuoteCommandHandler started for author {Author}",
            request.Author);

        // Apply domain validation and create the Quote.
        var creation = _quoteFactory.Create(
            request.Author,
            request.Text,
            request.OwnerId);

        // Return validation errors without saving.
        if (!creation.IsSuccess)
        {
            _logger.LogWarning(
                "Quote creation failed validation.");

            return creation;
        }

        // Persist the valid Quote.
        var createdQuote = await _repository.AddAsync(
            creation.Quote!,
            cancellationToken);

        // Log successful quote creation.
        _logger.LogInformation(
            "Quote created successfully with ID {QuoteId}",
            createdQuote.Id);

        // Return the successfully created Quote.
        return QuoteCreationResult.Success(createdQuote);
    }
}

