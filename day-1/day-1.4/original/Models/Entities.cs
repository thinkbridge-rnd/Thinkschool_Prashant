namespace LegacyOrders.Models;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Email { get; set; }
    public bool IsActive { get; set; }
    public string Tier { get; set; }
    public int LoyaltyPoints { get; set; }
    public DateTime? LastOrderAtUtc { get; set; }
}

public class Product
{
    public int Id { get; set; }
    public string Sku { get; set; }
    public string Name { get; set; }
    public decimal UnitPrice { get; set; }
    public int StockQuantity { get; set; }
    public bool IsActive { get; set; }
}

public class Coupon
{
    public int Id { get; set; }
    public string Code { get; set; }
    public decimal PercentOff { get; set; }
    public decimal MinimumOrderAmount { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool IsActive { get; set; }
    public int TimesUsed { get; set; }
    public int? MaxUses { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string Status { get; set; }
    public string ShippingMethod { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public string CouponCode { get; set; }
    public string Notes { get; set; }
    public List<OrderItem> Items { get; set; } = new List<OrderItem>();
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineDiscount { get; set; }
    public decimal LineTotal { get; set; }
}

public class OrderAudit
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string Action { get; set; }
    public string Details { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
