using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Domain;

namespace QuotesApi.Middleware;

public sealed class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    public ExceptionMiddleware(
        RequestDelegate next, ILogger<ExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (CollectionRuleViolationException exception)
        {
            // An aggregate invariant was broken (duplicate quote, name length, max items, ...): 400.
            _logger.LogWarning("Collection rule violated on {Field}: {Message}", exception.Field, exception.Message);

            await WriteProblemAsync(context, new HttpValidationProblemDetails(
                new Dictionary<string, string[]> { [exception.Field] = [exception.Message] })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Collection rule violated",
                Detail = exception.Message,
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            });
        }
        catch (CollectionItemNotFoundException exception)
        {
            await WriteProblemAsync(context, new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Quote not in collection",
                Detail = exception.Message,
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.5",
            });
        }
        catch (BadHttpRequestException exception)
        {
            // Malformed request body (invalid JSON, wrong types): the client's fault, so 400 - not 500.
            _logger.LogWarning("Bad request for {Method} {Path}: {Message}",
                context.Request.Method, context.Request.Path, exception.Message);

            await WriteProblemAsync(context, new ProblemDetails
            {
                Status = exception.StatusCode,
                Title = "Invalid request body",
                Detail = "The request body is not valid JSON for this endpoint.",
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            });
        }
        catch (OperationCanceledException)
            when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Request {Method} {Path} was cancelled by the client",
                context.Request.Method, context.Request.Path);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Unhandled exception for {Method} {Path}",
                context.Request.Method, context.Request.Path);

            if (context.Response.HasStarted)
                throw;

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Type = "https://www.rfc-editor.org/rfc/rfc9110#section-15.6.1",
                Instance = context.Request.Path
            };

            await context.Response.WriteAsJsonAsync(
                problem, cancellationToken: context.RequestAborted);
        }
    }

    private static async Task WriteProblemAsync<TProblem>(HttpContext context, TProblem problem)
        where TProblem : ProblemDetails
    {
        if (context.Response.HasStarted)
            throw new InvalidOperationException("The response has already started; cannot write ProblemDetails.");

        problem.Instance = context.Request.Path;
        problem.Extensions["traceId"] = System.Diagnostics.Activity.Current?.Id ?? context.TraceIdentifier;

        context.Response.Clear();
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}
