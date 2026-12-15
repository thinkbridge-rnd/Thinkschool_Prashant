using System.ComponentModel.DataAnnotations;

namespace OrderManagement.DTOs;

public sealed class CreateOrderRequest
{
    [Range(1, int.MaxValue)]
    public int CustomerId { get; init; }

    [Required, MinLength(1), MaxLength(50)]
    public List<CreateOrderItemRequest> Items { get; init; } = [];

    [StringLength(32)]
    public string? CouponCode { get; init; }

    /// <summary>"standard" (default) or "express".</summary>
    [StringLength(20)]
    public string? ShippingMethod { get; init; }

    [StringLength(500)]
    public string? Notes { get; init; }
}

public sealed class CreateOrderItemRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; init; }

    [Range(1, 100)]
    public int Quantity { get; init; }
}

public sealed record OrderResponse(
    int Id,
    int CustomerId,
    string Status,
    string ShippingMethod,
    string? CouponCode,
    decimal Subtotal,
    decimal Discount,
    decimal ShippingCost,
    decimal Tax,
    decimal Total,
    DateTime CreatedAtUtc,
    IReadOnlyList<OrderItemResponse> Items);

public sealed record OrderItemResponse(int ProductId, int Quantity, decimal UnitPrice, decimal LineDiscount, decimal LineTotal);
