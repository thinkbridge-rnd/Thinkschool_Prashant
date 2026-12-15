using Microsoft.EntityFrameworkCore;
using OrderManagement.Data;
using OrderManagement.Domain;
using OrderManagement.Models;

namespace OrderManagement.Repositories;

public interface IOrderRepository
{
    Task<Customer?> GetCustomerAsync(int id, CancellationToken cancellationToken);

    /// <summary>All requested products in ONE query (the original ran one query per order line).</summary>
    Task<IReadOnlyDictionary<int, Product>> GetProductsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken);

    Task<Coupon?> GetCouponAsync(string code, CancellationToken cancellationToken);

    Task<Order?> GetOrderAsync(int id, CancellationToken cancellationToken);

    void Add(Order order);

    /// <summary>Writes every tracked change (order, items, audit, stock, coupon, loyalty) in one transaction.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed class OrderRepository(OrdersDbContext db, ILogger<OrderRepository> logger) : IOrderRepository
{
    public Task<Customer?> GetCustomerAsync(int id, CancellationToken cancellationToken) =>
        db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<int, Product>> GetProductsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
        await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);

    public Task<Coupon?> GetCouponAsync(string code, CancellationToken cancellationToken) =>
        db.Coupons.FirstOrDefaultAsync(c => c.Code == code, cancellationToken);

    public Task<Order?> GetOrderAsync(int id, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking().Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public void Add(Order order) => db.Orders.Add(order);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Another order changed the stock between our read and our write.
            logger.LogWarning(ex, "Stock changed by a concurrent order; rejecting this order");
            throw new ConflictException("Stock changed while the order was being placed. Please try again.", ex);
        }
        catch (DbUpdateException ex)
        {
            // The original swallowed this and still answered "success". Log it and let it fail the request.
            logger.LogError(ex, "Saving the order failed");
            throw;
        }
    }
}
