using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LegacyOrders.Controllers;
using LegacyOrders.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LegacyOrders.CharacterizationTests;

// Seed data (original/Data/LegacyDbContext.cs):
//   customer 1 = Gold, active        customer 2 = Standard, active
//   product 1  = Mechanical Keyboard, 25.00, stock 4
//   product 2  = USB-C Hub, 40.00, stock 50
//   coupon SAVE10 = 10% off, minimum order 50

/// <summary>The three unit-level scenarios, calling the original controller directly.</summary>
public sealed class LegacyOrderControllerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public LegacyOrderControllerTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    private LegacyDbContext NewDb(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<LegacyDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptors)
            .Options;
        var db = new LegacyDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    private static OrderController NewController(LegacyDbContext db)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Shipping:StandardRate"] = "9.99",
            ["Shipping:ExpressRate"] = "19.99",
            ["Shipping:FreeShippingThreshold"] = "100",
        }).Build();
        return new OrderController(db, NullLogger<OrderController>.Instance, config)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [Fact]
    public async Task OrderingExactlyTheRemainingStock_Succeeds_AndLeavesStockAtZero()
    {
        using var db = NewDb();
        var controller = NewController(db);

        var result = await controller.CreateOrder(new OrderRequest
        {
            CustomerId = 2,
            Items = [new OrderLine { ProductId = 1, Quantity = 4 }],   // stock is exactly 4
        });

        Assert.True(controller.Response.StatusCode is 200 or 201,
            $"Expected success, got HTTP {controller.Response.StatusCode}: {JsonSerializer.Serialize(result)}");
        Assert.Equal(0, db.Products.AsNoTracking().Single(p => p.Id == 1).StockQuantity);
    }

    [Fact]
    public async Task UnknownCoupon_IsRejectedAsBadRequest_NotACrash()
    {
        using var db = NewDb();
        var controller = NewController(db);

        await controller.CreateOrder(new OrderRequest
        {
            CustomerId = 2,
            Items = [new OrderLine { ProductId = 2, Quantity = 1 }],
            CouponCode = "NOPE",
        });

        Assert.Equal(400, controller.Response.StatusCode);
    }

    [Fact]
    public async Task FailedSave_IsNotReportedAsSuccess()
    {
        using var db = NewDb(new FailOrderInsertInterceptor());
        var controller = NewController(db);

        object result;
        try
        {
            result = await controller.CreateOrder(new OrderRequest
            {
                CustomerId = 2,
                Items = [new OrderLine { ProductId = 2, Quantity = 1 }],
            });
        }
        catch (DbUpdateException)
        {
            return; // the failure surfaced: that is the correct behaviour
        }

        var json = JsonSerializer.SerializeToElement(result);
        Assert.False(json.GetProperty("success").GetBoolean(),
            $"The database save failed but the API reported success (HTTP {controller.Response.StatusCode}): {json}");
    }
}

/// <summary>The integration scenario, through the real HTTP pipeline of the original app.</summary>
public sealed class LegacyOrdersApiTests : IClassFixture<LegacyApiFactory>
{
    private readonly LegacyApiFactory _factory;

    public LegacyOrdersApiTests(LegacyApiFactory factory) => _factory = factory;

    [Fact]
    public async Task PostOrder_GoldCustomerBuysAllKeyboardsWithCoupon_Returns201WithCorrectTotals()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/orders", new
        {
            customerId = 1,
            items = new[] { new { productId = 1, quantity = 4 } },
            couponCode = "SAVE10",
        });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"Expected 201, got {(int)response.StatusCode}: {body}");
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal(100.00m, json.GetProperty("subtotal").GetDecimal());
        Assert.Equal(20.00m, json.GetProperty("discount").GetDecimal());
        Assert.Equal(86.40m, json.GetProperty("total").GetDecimal());
    }
}

public sealed class LegacyApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<LegacyDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<LegacyDbContext>>();
            services.AddDbContext<LegacyDbContext>(o => o.UseSqlite(_connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

/// <summary>Simulates the database rejecting the order INSERT (outage, constraint, disk full).</summary>
internal sealed class FailOrderInsertInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ThrowIfOrderInserted(eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ThrowIfOrderInserted(eventData);
        return ValueTask.FromResult(result);
    }

    private static void ThrowIfOrderInserted(DbContextEventData eventData)
    {
        if (eventData.Context!.ChangeTracker.Entries<LegacyOrders.Models.Order>().Any(e => e.State == EntityState.Added))
            throw new DbUpdateException("Simulated database failure while inserting the order.");
    }
}
