using System.ComponentModel.DataAnnotations;

namespace OrderManagement.Options;

/// <summary>
/// Every pricing rule that was a magic number or a swallowed config parse in the original.
/// Bound from the "Pricing" section and validated at startup: bad config stops the app
/// instead of silently mis-pricing orders.
/// </summary>
public sealed class PricingOptions
{
    public const string SectionName = "Pricing";

    [Range(0, 1000)] public decimal StandardShippingRate { get; init; } = 9.99m;
    [Range(0, 1000)] public decimal ExpressShippingRate { get; init; } = 19.99m;
    [Range(0, 100_000)] public decimal FreeShippingThreshold { get; init; } = 100m;
    [Range(0, 1)] public decimal TaxRate { get; init; } = 0.08m;
    [Range(1, 1000)] public int BulkDiscountMinQuantity { get; init; } = 10;
    [Range(0, 1)] public decimal BulkDiscountRate { get; init; } = 0.05m;
    [Range(0, 1)] public decimal GoldTierDiscountRate { get; init; } = 0.10m;
    [Range(0, 1)] public decimal SilverTierDiscountRate { get; init; } = 0.05m;
}
