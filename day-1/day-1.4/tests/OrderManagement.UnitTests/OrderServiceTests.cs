using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OrderManagement.Domain;
using OrderManagement.DTOs;
using OrderManagement.Models;
using OrderManagement.Options;
using OrderManagement.Repositories;
using OrderManagement.Services;
using Xunit;

namespace OrderManagement.UnitTests;

/// <summary>
/// The same three scenarios as tests/LegacyOrders.CharacterizationTests, which FAIL on the original.
/// Here they run against OrderService with an in-memory fake repository (no database, no HTTP).
/// </summary>
public sealed class OrderServiceTests
{
    [Fact] // Off-by-one (original L98: Quantity >= StockQuantity)
    public async Task OrderingExactlyTheRemainingStock_Succeeds_AndLeavesStockAtZero()
    {
        var repository = new FakeOrderRepository();
        var keyboard = repository.AddProduct(id: 1, price: 25.00m, stock: 4);
        var service = NewService(repository);

        var result = await service.CreateAsync(new CreateOrderRequest
        {
            CustomerId = 2,
            Items = [new CreateOrderItemRequest { ProductId = 1, Quantity = 4 }],
        }, CancellationToken.None);

        Assert.Equal(0, keyboard.StockQuantity);
        Assert.Equal(1, repository.SaveCount);
        Assert.Equal(100.00m, result.Subtotal);
        Assert.Single(result.Items);
    }

    [Fact] // Null dereference (original L147-148: coupon.IsActive on a null coupon)
    public async Task UnknownCoupon_IsRejectedAsValidationError_NotACrash()
    {
        var repository = new FakeOrderRepository();
        repository.AddProduct(id: 2, price: 40.00m, stock: 50);
        var service = NewService(repository);

        var ex = await Assert.ThrowsAsync<OrderValidationException>(() => service.CreateAsync(new CreateOrderRequest
        {
            CustomerId = 2,
            Items = [new CreateOrderItemRequest { ProductId = 2, Quantity = 1 }],
            CouponCode = "NOPE",
        }, CancellationToken.None));

        Assert.Equal(400, ex.StatusCode);
        Assert.Contains("NOPE", ex.Message);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact] // Swallowed save (original L236-240: try { SaveChanges(); } catch { } then "success")
    public async Task FailedSave_IsNotReportedAsSuccess()
    {
        var repository = new FakeOrderRepository { FailOnSave = true };
        repository.AddProduct(id: 2, price: 40.00m, stock: 50);
        var service = NewService(repository);

        await Assert.ThrowsAsync<DbUpdateException>(() => service.CreateAsync(new CreateOrderRequest
        {
            CustomerId = 2,
            Items = [new CreateOrderItemRequest { ProductId = 2, Quantity = 1 }],
        }, CancellationToken.None));
    }

    private static OrderService NewService(IOrderRepository repository) => new(
        repository,
        Microsoft.Extensions.Options.Options.Create(new PricingOptions()),
        TimeProvider.System,
        NullLogger<OrderService>.Instance);

    private sealed class FakeOrderRepository : IOrderRepository
    {
        private readonly Dictionary<int, Customer> _customers = new()
        {
            [1] = new Customer { Id = 1, Name = "Asha Rao", Email = "asha@example.com", IsActive = true, Tier = CustomerTiers.Gold },
            [2] = new Customer { Id = 2, Name = "Ben Carter", Email = "ben@example.com", IsActive = true, Tier = CustomerTiers.Standard },
        };
        private readonly Dictionary<int, Product> _products = [];
        private readonly Dictionary<string, Coupon> _coupons = new()
        {
            ["SAVE10"] = new Coupon { Id = 1, Code = "SAVE10", PercentOff = 10m, MinimumOrderAmount = 50m, ExpiresAtUtc = DateTime.MaxValue, IsActive = true },
        };
        private readonly List<Order> _orders = [];
        private Order? _pending;

        public bool FailOnSave { get; init; }
        public int SaveCount { get; private set; }

        public Product AddProduct(int id, decimal price, int stock)
        {
            var product = new Product { Id = id, Sku = $"SKU-{id}", Name = $"Product {id}", UnitPrice = price, StockQuantity = stock, IsActive = true };
            _products[id] = product;
            return product;
        }

        public Task<Customer?> GetCustomerAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(_customers.GetValueOrDefault(id));

        public Task<IReadOnlyDictionary<int, Product>> GetProductsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<int, Product>>(_products.Where(p => ids.Contains(p.Key)).ToDictionary());

        public Task<Coupon?> GetCouponAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(_coupons.GetValueOrDefault(code));

        public Task<Order?> GetOrderAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(_orders.FirstOrDefault(o => o.Id == id));

        public void Add(Order order) => _pending = order;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            if (FailOnSave)
                throw new DbUpdateException("Simulated database failure while inserting the order.");

            if (_pending is not null)
            {
                _pending.Id = _orders.Count + 1;
                _orders.Add(_pending);
                _pending = null;
            }
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
