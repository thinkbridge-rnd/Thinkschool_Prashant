using Microsoft.AspNetCore.Mvc;

namespace QuotesApi.Controllers;

/// <summary>Shared helpers for the API's controllers.</summary>
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    /// 400 application/problem+json with an "errors" map, built by MVC's ProblemDetailsFactory
    /// (status, type, title and traceId filled in), the same shape automatic model validation returns.
    /// </summary>
    protected IActionResult ValidationFailed(IReadOnlyDictionary<string, string[]> errors)
    {
        foreach (var (field, messages) in errors)
            foreach (var message in messages)
                ModelState.AddModelError(field, message);

        return ValidationProblem(ModelState);
    }
}
