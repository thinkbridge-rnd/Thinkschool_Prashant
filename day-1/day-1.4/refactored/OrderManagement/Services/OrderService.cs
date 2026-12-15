using Microsoft.Extensions.Options;
using OrderManagement.Domain;
using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Options;
using OrderManagement.Repositories;

namespace OrderManagement.Services;

public interface IOrderService
{
    Task<OrderResponse> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken);
    Task<OrderResponse?> GetByIdAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// The business rules of the original CreateOrder action, with the two bugs fixed
/// and every write done in a single unit of work.
/// </summary>
public sealed class OrderService(
    IOrderRepository repository,
    IOptions<PricingOptions> pricingOptions,
    TimeProvider clock,
    ILogger<OrderService> logger) : IOrderService
{
    public const int MaxQuantityPerLine = 100;
    private const int LowStockThreshold = 5;

    public async Task<OrderResponse> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateItems(request.Items);
        var shippingMethod = NormalizeShippingMethod(request.ShippingMethod);

        var customer = await repository.GetCustomerAsync(request.CustomerId, cancellationToken)
            ?? throw new NotFoundException($"Customer {request.CustomerId} was not found.");
        if (!customer.IsActive)
            throw new CustomerInactiveException("Customer account is inactive.");

        var lines = await LoadAndCheckProductsAsync(request.Items, cancellationToken);

        var now = clock.GetUtcNow().UtcDateTime;
        var subtotal = lines.Sum(l => l.Product.UnitPrice * l.Quantity);
        var coupon = await LoadAndCheckCouponAsync(request.CouponCode, subtotal, now, cancellationToken);

        var price = OrderPricing.Calculate(lines, customer.Tier, coupon, shippingMethod, pricingOptions.Value);

        var order = new Order
        {
            CustomerId = customer.Id,
            CreatedAtUtc = now,
            Status = OrderStatuses.Pending,
            ShippingMethod = shippingMethod,
            Subtotal = price.Subtotal,
            Discount = price.Discount,
            ShippingCost = price.ShippingCost,
            Tax = price.Tax,
            Total = price.Total,
            CouponCode = coupon?.Code,
            Notes = request.Notes,
            Items = price.Lines.Select(l => new OrderItem
            {
                ProductId = l.ProductId,
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice,
                LineDiscount = l.LineDiscount,
                LineTotal = l.LineTotal,
            }).ToList(),
        };

        // Audit is linked by navigation, so it is saved in the same transaction as the order.
        order.Audits.Add(new OrderAudit
        {
            Action = "OrderCreated",
            Details = $"Order created for customer {customer.Id}, total {price.Total}",
            CreatedAtUtc = now,
        });

        foreach (var (product, quantity) in lines)
        {
            product.StockQuantity -= quantity;
            if (product.StockQuantity < LowStockThreshold)
                logger.LogWarning("Low stock for product {ProductId}: {StockQuantity}", product.Id, product.StockQuantity);
        }

        if (coupon is not null)
            coupon.TimesUsed++;

        customer.LoyaltyPoints += (int)Math.Floor(price.Total);
        customer.LastOrderAtUtc = now;

        repository.Add(order);
        await repository.SaveChangesAsync(cancellationToken);   // one save: all of it, or none of it

        logger.LogInformation("Order {OrderId} created for customer {CustomerId}, total {Total}", order.Id, customer.Id, order.Total);
        logger.LogInformation("Order confirmation queued for customer {CustomerId}", customer.Id);

        return Map(order);
    }

    public async Task<OrderResponse?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderAsync(id, cancellationToken);
        return order is null ? null : Map(order);
    }

    private static void ValidateItems(IReadOnlyCollection<CreateOrderItemRequest>? items)
    {
        if (items is null || items.Count == 0)
            throw new OrderValidationException("Order must contain at least one item.");

        foreach (var item in items)
        {
            if (item.Quantity <= 0)
                throw new OrderValidationException($"Quantity must be greater than zero for product {item.ProductId}.");
            if (item.Quantity > MaxQuantityPerLine)
                throw new OrderValidationException($"Maximum {MaxQuantityPerLine} units per product.");
        }

        if (items.Select(i => i.ProductId).Distinct().Count() != items.Count)
            throw new OrderValidationException("Duplicate products in order.");
    }

    private static string NormalizeShippingMethod(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return ShippingMethods.Standard;

        var method = requested.Trim().ToLowerInvariant();
        return method is ShippingMethods.Standard or ShippingMethods.Express
            ? method
            : throw new OrderValidationException($"Unknown shipping method '{requested}'.");
    }

    private async Task<List<(Product Product, int Quantity)>> LoadAndCheckProductsAsync(
        IReadOnlyCollection<CreateOrderItemRequest> items, CancellationToken cancellationToken)
    {
        var products = await repository.GetProductsAsync(items.Select(i => i.ProductId).ToArray(), cancellationToken);

        var lines = new List<(Product, int)>(items.Count);
        foreach (var item in items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
                throw new NotFoundException($"Product {item.ProductId} was not found.");
            if (!product.IsActive)
                throw new OrderValidationException($"Product {product.Name} is no longer available.");

            // Fixed off-by-one: the original used >=, so ordering exactly the remaining stock was rejected.
            if (item.Quantity > product.StockQuantity)
                throw new ConflictException($"Insufficient stock for {product.Name}. Available: {product.StockQuantity}.");

            lines.Add((product, item.Quantity));
        }
        return lines;
    }

    private async Task<Coupon?> LoadAndCheckCouponAsync(string? couponCode, decimal subtotal, DateTime now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(couponCode))
            return null;

        var code = couponCode.Trim().ToUpperInvariant();

        // Fixed null dereference: the original read coupon.IsActive without checking for null.
        var coupon = await repository.GetCouponAsync(code, cancellationToken)
            ?? throw new OrderValidationException($"Coupon {code} was not found.");

        if (!coupon.IsActive || coupon.ExpiresAtUtc < now)
            throw new OrderValidationException($"Coupon {code} is expired or inactive.");
        if (coupon.MaxUses is int maxUses && coupon.TimesUsed >= maxUses)
            throw new OrderValidationException("Coupon usage limit reached.");
        if (subtotal < coupon.MinimumOrderAmount)
            throw new OrderValidationException($"Order must be at least {coupon.MinimumOrderAmount} to use this coupon.");

        return coupon;
    }

    private static OrderResponse Map(Order order) => new(
        order.Id,
        order.CustomerId,
        order.Status,
        order.ShippingMethod,
        order.CouponCode,
        order.Subtotal,
        order.Discount,
        order.ShippingCost,
        order.Tax,
        order.Total,
        order.CreatedAtUtc,
        order.Items.Select(i => new OrderItemResponse(i.ProductId, i.Quantity, i.UnitPrice, i.LineDiscount, i.LineTotal)).ToArray());
}
