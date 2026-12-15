namespace OrderManagement.Domain;

/// <summary>
/// A business rule rejected the order. Each subtype carries the HTTP status it maps to,
/// so the middleware can turn it into a ProblemDetails response without a big switch.
/// </summary>
public abstract class OrderException(string message, int statusCode, string title, Exception? inner = null)
    : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}

/// <summary>400: the request is well-formed but breaks an order rule (bad coupon, inactive product, ...).</summary>
public sealed class OrderValidationException(string message)
    : OrderException(message, StatusCodes.Status400BadRequest, "Invalid order");

/// <summary>404: the customer or a product does not exist.</summary>
public sealed class NotFoundException(string message)
    : OrderException(message, StatusCodes.Status404NotFound, "Not found");

/// <summary>403: the customer exists but may not place orders.</summary>
public sealed class CustomerInactiveException(string message)
    : OrderException(message, StatusCodes.Status403Forbidden, "Customer inactive");

/// <summary>409: not enough stock, or stock changed under us while saving.</summary>
public sealed class ConflictException(string message, Exception? inner = null)
    : OrderException(message, StatusCodes.Status409Conflict, "Conflict", inner);
