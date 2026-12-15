using Microsoft.AspNetCore.Mvc;
using OrderManagement.Domain;

namespace OrderManagement.Middleware;

/// <summary>
/// The one place exceptions become HTTP responses. Business rule failures map to their own status;
/// anything else is logged as an error and returned as a 500. Nothing is swallowed.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OrderException ex)
        {
            logger.LogWarning("Order rejected ({StatusCode}): {Reason}", ex.StatusCode, ex.Message);
            await WriteProblemAsync(context, ex.StatusCode, ex.Title, ex.Message);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request cancelled by the client");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception while processing {Path}", context.Request.Path);
            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError,
                "An unexpected error occurred", "The server could not complete the request.");
        }
    }

    private static async Task WriteProblemAsync(HttpContext context, int status, string title, string detail)
    {
        if (context.Response.HasStarted)
            throw new InvalidOperationException("The response has already started; cannot write a ProblemDetails body.");

        context.Response.Clear();
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
        }, options: null, contentType: "application/problem+json");
    }
}
