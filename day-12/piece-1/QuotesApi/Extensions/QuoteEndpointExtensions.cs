
// using System.ComponentModel.DataAnnotations;
// using System.Security.Claims;
// using Microsoft.AspNetCore.Authorization;
// using QuotesApi.Auth;
// using QuotesApi.DTOs;
// using QuotesApi.Models;
// using QuotesApi.Repositories;
// using QuotesApi.Services;
// using MediatR;
// using QuotesApi.Queries;

// namespace QuotesApi.Extensions;

// public static class QuoteEndpointExtensions
// {
//     public static WebApplication MapQuoteEndpoints(
//         this WebApplication app)
//     {


//         var group = app.MapGroup("/api/quotes");

//         // Day 12: CQRS read-model endpoint
//         group.MapGet("/read-model", async (
//             ISender sender,
//             CancellationToken cancellationToken) =>
//         {
//             var quotes = await sender.Send(
//                 new GetQuotesQuery(),
//                 cancellationToken);

//             return Results.Ok(quotes);
//         });

//         // N+1 endpoint. ?count= sets how many authors (default 100, 1 to 200): 1 + count SQL queries.
//         group.MapGet("/slow-quotes", async (
//             int? count,
//             IQuoteRepository repository,
//             CancellationToken ct) =>
//         {
//             var authorCount = count ?? 100;
//             if (authorCount < 1 || authorCount > 200)
//             {
//                 return Results.ValidationProblem(
//                     new Dictionary<string, string[]>
//                     {
//                         ["count"] = ["Count must be between 1 and 200."]
//                     });
//             }

//             var result = await repository.Slow(authorCount, ct);

//             return Results.Ok(result);
//         });

//         // Day 11 Task 2: the fixed endpoint. Same input, same JSON as /slow-quotes, but 1 SQL query.
//         group.MapGet("/fast-quotes", async (
//             int? count,
//             IQuoteRepository repository,
//             CancellationToken ct) =>
//         {
//             var authorCount = count ?? 100;
//             if (authorCount < 1 || authorCount > 200)
//             {
//                 return Results.ValidationProblem(
//                     new Dictionary<string, string[]>
//                     {
//                         ["count"] = ["Count must be between 1 and 200."]
//                     });
//             }

//             var result = await repository.Fast(authorCount, ct);

//             return Results.Ok(result);
//         });

//         // GET: Retrieve quotes with pagination
//         group.MapGet("/", async (
//             int? page,
//             int? size,
//             IQuoteRepository repository,
//             CancellationToken cancellationToken) =>
//         {
//             var currentPage = page ?? 1;
//             var pageSize = size ?? 10;

//             if (currentPage < 1 || pageSize < 1 || pageSize > 100)
//             {
//                 return Results.ValidationProblem(
//                     new Dictionary<string, string[]>
//                     {
//                         ["page/size"] = new[]
//                         {
//                             "Page must be at least 1 and size must be between 1 and 100."
//                         }
//                     });
//             }

//             var quotes = await repository.GetAllAsync(
//                 currentPage,
//                 pageSize,
//                 cancellationToken);

//             return Results.Ok(quotes.Select(QuoteResponse.From));
//         });

//         // GET: Each author with quote count and latest quote (one CTE query)
//         group.MapGet("/authors", async (
//             IQuoteRepository repository,
//             CancellationToken cancellationToken) =>
//             Results.Ok(await repository.GetAuthorSummariesAsync(cancellationToken)));

//         // POST: Create a quote
//         group.MapPost("/", async (
//             CreateQuoteRequest request, //middleware to check rules for context
//             ClaimsPrincipal user,
//             IQuoteFactory quoteFactory,
//             IQuoteRepository repository,// interface for routes
//             CancellationToken cancellationToken) =>
//         {
//             var errors = new Dictionary<string, string[]>();

//             var validationResults = new List<ValidationResult>();

//             var isValid = Validator.TryValidateObject(
//                 request,
//                 new ValidationContext(request),
//                 validationResults,
//                 validateAllProperties: true);

//             if (!isValid)
//             {
//                 foreach (var result in validationResults)
//                 {
//                     var key = result.MemberNames.FirstOrDefault() ?? "request";
//                     errors[key] = result.ErrorMessage is null
//                         ? new[] { "Invalid value." }
//                         : new[] { result.ErrorMessage };
//                 }

//                 return Results.ValidationProblem(errors);
//             }

//             var creation = quoteFactory.Create(
//                 request.Author,
//                 request.Text,
//                 user.GetUserId());
//             if (!creation.IsSuccess)
//             {
//                 return Results.ValidationProblem(
//                     creation.Errors.ToDictionary(e => e.Key, e => e.Value));
//             }

//             var createdQuote = await repository.AddAsync(
//                 creation.Quote!,
//                 cancellationToken);

//             return Results.Ok(QuoteResponse.From(createdQuote));
//         })
//         .RequireAuthorization(Policies.CanWriteQuotes);

//         // GET: Retrieve a quote by ID
//         group.MapGet("/{id:int}", async (
//             int id,
//             IQuoteRepository repository,
//             CancellationToken cancellationToken) =>
//         {
//             var quote = await repository.GetByIdAsync(
//                 id,
//                 cancellationToken);

//             return quote is null
//                 ? Results.NotFound()
//                 : Results.Ok(QuoteResponse.From(quote));
//         });

//         // DELETE: Delete a quote
//         group.MapDelete("/{id:int}", async (
//             int id,
//             ClaimsPrincipal user,
//             IAuthorizationService authorizationService,
//             IQuoteRepository repository,
//             CancellationToken cancellationToken) =>
//         {
//             // Resource-based authorization: load the quote first, then ask
//             // "may THIS user delete THIS quote?" with the policy.
//             var quote = await repository.GetByIdAsync(id, cancellationToken);
//             if (quote is null)
//             {
//                 return Results.NotFound();
//             }

//             var authorization = await authorizationService.AuthorizeAsync(
//                 user,
//                 quote,
//                 Policies.CanDeleteQuote);
//             if (!authorization.Succeeded)
//             {
//                 // The endpoint-level (resource-based) check produces its own 403 body.
//                 return Results.Problem(
//                     statusCode: StatusCodes.Status403Forbidden,
//                     title: "Forbidden",
//                     detail: "Only the quote's owner or an admin can delete it.");
//             }

//             var deleted = await repository.DeleteAsync(
//                 id,
//                 cancellationToken);

//             return deleted
//                 ? Results.NoContent()
//                 : Results.NotFound();
//         })
//         .RequireAuthorization(); // must be signed in; the per-quote rule runs inside the handler


//         return app;
//     }
// }



using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using QuotesApi.Auth;
using QuotesApi.DTOs;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;
using MediatR;
using QuotesApi.Queries;
using QuotesApi.Commands;

namespace QuotesApi.Extensions;

public static class QuoteEndpointExtensions
{
    public static WebApplication MapQuoteEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/api/quotes");

        // Day 12: CQRS read-model endpoint
        group.MapGet("/read-model", async (
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var quotes = await sender.Send(
                new GetQuotesQuery(),
                cancellationToken);

            return Results.Ok(quotes);
        });

        // N+1 endpoint. ?count= sets how many authors (default 100, 1 to 200): 1 + count SQL queries.
        group.MapGet("/slow-quotes", async (
            int? count,
            IQuoteRepository repository,
            CancellationToken ct) =>
        {
            var authorCount = count ?? 100;
            if (authorCount < 1 || authorCount > 200)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["count"] = ["Count must be between 1 and 200."]
                    });
            }

            var result = await repository.Slow(authorCount, ct);

            return Results.Ok(result);
        });

        // Day 11 Task 2: the fixed endpoint. Same input, same JSON as /slow-quotes, but 1 SQL query.
        group.MapGet("/fast-quotes", async (
            int? count,
            IQuoteRepository repository,
            CancellationToken ct) =>
        {
            var authorCount = count ?? 100;
            if (authorCount < 1 || authorCount > 200)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["count"] = ["Count must be between 1 and 200."]
                    });
            }

            var result = await repository.Fast(authorCount, ct);

            return Results.Ok(result);
        });

        // GET: Retrieve quotes with pagination
        group.MapGet("/", async (
            int? page,
            int? size,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            var currentPage = page ?? 1;
            var pageSize = size ?? 10;

            if (currentPage < 1 || pageSize < 1 || pageSize > 100)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["page/size"] = new[]
                        {
                            "Page must be at least 1 and size must be between 1 and 100."
                        }
                    });
            }

            var quotes = await repository.GetAllAsync(
                currentPage,
                pageSize,
                cancellationToken);

            return Results.Ok(quotes.Select(QuoteResponse.From));
        });

        // GET: Each author with quote count and latest quote (one CTE query)
        group.MapGet("/authors", async (
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
            Results.Ok(await repository.GetAuthorSummariesAsync(cancellationToken)));

        // POST: Create a quote using CQRS Command
        group.MapPost("/", async (
            CreateQuoteRequest request,
            ClaimsPrincipal user,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            var errors = new Dictionary<string, string[]>();

            var validationResults = new List<ValidationResult>();

            var isValid = Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true);

            if (!isValid)
            {
                foreach (var result in validationResults)
                {
                    var key = result.MemberNames.FirstOrDefault() ?? "request";

                    errors[key] = result.ErrorMessage is null
                        ? new[] { "Invalid value." }
                        : new[] { result.ErrorMessage };
                }

                return Results.ValidationProblem(errors);
            }

            // Send the command to the MediatR handler.
            var creation = await sender.Send(
                new CreateQuoteCommand(
                    request.Author,
                    request.Text,
                    user.GetUserId()),
                cancellationToken);

            // Return domain validation errors.
            if (!creation.IsSuccess)
            {
                return Results.ValidationProblem(
                    creation.Errors.ToDictionary(
                        e => e.Key,
                        e => e.Value));
            }

            // Return the successfully created quote.
            return Results.Ok(
                QuoteResponse.From(creation.Quote!));
        })
        .RequireAuthorization(Policies.CanWriteQuotes);

        // GET: Retrieve a quote by ID
        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            var quote = await repository.GetByIdAsync(
                id,
                cancellationToken);

            return quote is null
                ? Results.NotFound()
                : Results.Ok(QuoteResponse.From(quote));
        });

        // DELETE: Delete a quote
        group.MapDelete("/{id:int}", async (
            int id,
            ClaimsPrincipal user,
            IAuthorizationService authorizationService,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            // Resource-based authorization: load the quote first, then ask
            // "may THIS user delete THIS quote?" with the policy.
            var quote = await repository.GetByIdAsync(id, cancellationToken);
            if (quote is null)
            {
                return Results.NotFound();
            }

            var authorization = await authorizationService.AuthorizeAsync(
                user,
                quote,
                Policies.CanDeleteQuote);

            if (!authorization.Succeeded)
            {
                // The endpoint-level (resource-based) check produces its own 403 body.
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Forbidden",
                    detail: "Only the quote's owner or an admin can delete it.");
            }

            var deleted = await repository.DeleteAsync(
                id,
                cancellationToken);

            return deleted
                ? Results.NoContent()
                : Results.NotFound();
        })
        .RequireAuthorization(); // must be signed in; the per-quote rule runs inside the handler

        return app;
    }
}
