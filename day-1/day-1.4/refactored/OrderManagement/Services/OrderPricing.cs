using OrderManagement.Models;
using OrderManagement.Options;

namespace OrderManagement.Services;

public sealed record PricedLine(int ProductId, int Quantity, decimal UnitPrice, decimal LineDiscount, decimal LineTotal);

public sealed record OrderPrice(
    IReadOnlyList<PricedLine> Lines,
    decimal Subtotal,
    decimal Discount,
    decimal ShippingCost,
    decimal Tax,
    decimal Total);

/// <summary>
/// The pricing rules of the original action (L107-200), as a pure function: no database, no HTTP,
/// so every rule can be unit tested on its own. Behaviour is unchanged:
/// bulk discount per line, customer tier discount, coupon, discount capped at the subtotal,
/// shipping (free standard shipping from the threshold), then tax on the discounted amount.
/// </summary>
public static class OrderPricing
{
    public static OrderPrice Calculate(
        IReadOnlyList<(Product Product, int Quantity)> lines,
        string customerTier,
        Coupon? coupon,
        string shippingMethod,
        PricingOptions options)
    {
        var priced = lines.Select(line =>
        {
            var amount = line.Product.UnitPrice * line.Quantity;
            var lineDiscount = line.Quantity >= options.BulkDiscountMinQuantity
                ? Round(amount * options.BulkDiscountRate)
                : 0m;
            return new PricedLine(line.Product.Id, line.Quantity, line.Product.UnitPrice, lineDiscount, amount - lineDiscount);
        }).ToList();

        var subtotal = priced.Sum(l => l.UnitPrice * l.Quantity);
        var tierDiscount = Round(subtotal * TierRate(customerTier, options));
        var couponDiscount = coupon is null ? 0m : Round(subtotal * coupon.PercentOff / 100m);
        var discount = Math.Min(priced.Sum(l => l.LineDiscount) + tierDiscount + couponDiscount, subtotal);

        var shipping = shippingMethod == ShippingMethods.Express
            ? options.ExpressShippingRate
            : subtotal >= options.FreeShippingThreshold ? 0m : options.StandardShippingRate;

        var taxable = subtotal - discount;
        var tax = Round(taxable * options.TaxRate);

        return new OrderPrice(priced, subtotal, discount, shipping, tax, taxable + shipping + tax);
    }

    private static decimal TierRate(string tier, PricingOptions options) => tier switch
    {
        _ when string.Equals(tier, CustomerTiers.Gold, StringComparison.OrdinalIgnoreCase) => options.GoldTierDiscountRate,
        _ when string.Equals(tier, CustomerTiers.Silver, StringComparison.OrdinalIgnoreCase) => options.SilverTierDiscountRate,
        _ => 0m,
    };

    private static decimal Round(decimal value) => Math.Round(value, 2);
}
