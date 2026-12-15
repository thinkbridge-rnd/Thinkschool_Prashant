using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.Data;
using OrderManagement.DTOs;
using Xunit;

namespace OrderManagement.IntegrationTests;

/// <summary>
/// The full HTTP pipeline (routing, model binding, controller, service, repository, EF Core, SQLite).
/// The same request FAILS on the original with 409 (off-by-one) - see tests/LegacyOrders.CharacterizationTests.
/// </summary>
public sealed class OrdersApiTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    [Fact]
    public async Task PostOrder_GoldCustomerBuysAllKeyboardsWithCoupon_Returns201WithCorrectTotals_AndSavesEverything()
    {
        var client = factory.CreateClient();

        // Seed: customer 1 = Gold, product 1 = keyboard 25.00 with stock 4, coupon SAVE10 = 10% (min 50).
        var post = await client.PostAsJsonAsync("/api/orders", new CreateOrderRequest
        {
            CustomerId = 1,
            Items = [new CreateOrderItemRequest { ProductId = 1, Quantity = 4 }],
            CouponCode = "SAVE10",
        });

        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        Assert.NotNull(post.Headers.Location);

        var order = await post.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.NotNull(order);
        Assert.True(order.Id > 0);
        Assert.Equal(100.00m, order.Subtotal);      // 4 x 25.00
        Assert.Equal(20.00m, order.Discount);       // Gold 10% + SAVE10 10%
        Assert.Equal(0.00m, order.ShippingCost);    // standard shipping is free from 100
        Assert.Equal(6.40m, order.Tax);             // 8% of 80.00
        Assert.Equal(86.40m, order.Total);
        Assert.Equal("SAVE10", order.CouponCode);

        // One unit of work: stock, coupon usage, loyalty and the audit row were all saved with the order.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        Assert.Equal(0, (await db.Products.SingleAsync(p => p.Id == 1)).StockQuantity);
        Assert.Equal(1, (await db.Coupons.SingleAsync(c => c.Code == "SAVE10")).TimesUsed);
        Assert.Equal(86, (await db.Customers.SingleAsync(c => c.Id == 1)).LoyaltyPoints);
        Assert.Equal(1, await db.OrderAudits.CountAsync(a => a.OrderId == order.Id));

        // The Location header points at a working GET that returns the same typed order.
        var get = await client.GetFromJsonAsync<OrderResponse>(post.Headers.Location);
        Assert.NotNull(get);
        Assert.Equal(order.Total, get.Total);
    }
}

public sealed class OrdersApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<OrdersDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<OrdersDbContext>>();
            services.AddDbContext<OrdersDbContext>(o => o.UseSqlite(_connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
