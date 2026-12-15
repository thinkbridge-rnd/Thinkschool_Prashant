namespace OrderManagement.Models;

public sealed class Customer
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Email { get; set; }
    public bool IsActive { get; set; }
    public string Tier { get; set; } = CustomerTiers.Standard;
    public int LoyaltyPoints { get; set; }
    public DateTime? LastOrderAtUtc { get; set; }
}

public sealed class Product
{
    public int Id { get; set; }
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public decimal UnitPrice { get; set; }

    /// <summary>Concurrency token: two orders racing for the last units cannot both win.</summary>
    public int StockQuantity { get; set; }

    public bool IsActive { get; set; }
}

public sealed class Coupon
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public decimal PercentOff { get; set; }
    public decimal MinimumOrderAmount { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool IsActive { get; set; }
    public int TimesUsed { get; set; }
    public int? MaxUses { get; set; }
}

public sealed class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string Status { get; set; } = OrderStatuses.Pending;
    public string ShippingMethod { get; set; } = ShippingMethods.Standard;
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public string? CouponCode { get; set; }
    public string? Notes { get; set; }
    public List<OrderItem> Items { get; set; } = [];
    public List<OrderAudit> Audits { get; set; } = [];
}

public sealed class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineDiscount { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class OrderAudit
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public required string Action { get; set; }
    public required string Details { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public static class CustomerTiers
{
    public const string Standard = "Standard";
    public const string Silver = "Silver";
    public const string Gold = "Gold";
}

public static class ShippingMethods
{
    public const string Standard = "standard";
    public const string Express = "express";
}

public static class OrderStatuses
{
    public const string Pending = "Pending";
}
