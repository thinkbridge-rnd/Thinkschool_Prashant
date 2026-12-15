using LegacyOrders.Models;
using Microsoft.EntityFrameworkCore;

namespace LegacyOrders.Data;

public class LegacyDbContext : DbContext
{
    public LegacyDbContext(DbContextOptions<LegacyDbContext> options) : base(options) { }

    public DbSet<Customer> Customers { get; set; }
    public DbSet<Product> Products { get; set; }
    public DbSet<Coupon> Coupons { get; set; }
    public DbSet<Order> Orders { get; set; }
    public DbSet<OrderItem> OrderItems { get; set; }
    public DbSet<OrderAudit> OrderAudits { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>().ToTable("Customers");
        modelBuilder.Entity<Product>().ToTable("Products");
        modelBuilder.Entity<Coupon>().ToTable("Coupons");
        modelBuilder.Entity<Order>().ToTable("Orders");
        modelBuilder.Entity<OrderItem>().ToTable("OrderItems");
        modelBuilder.Entity<OrderAudit>().ToTable("OrderAudits");

        modelBuilder.Entity<Order>()
            .HasMany(o => o.Items)
            .WithOne()
            .HasForeignKey(i => i.OrderId);

        modelBuilder.Entity<OrderItem>()
            .HasOne<Product>()
            .WithMany()
            .HasForeignKey(i => i.ProductId);

        modelBuilder.Entity<Order>()
            .HasOne<Customer>()
            .WithMany()
            .HasForeignKey(o => o.CustomerId);

        modelBuilder.Entity<OrderAudit>()
            .HasOne<Order>()
            .WithMany()
            .HasForeignKey(a => a.OrderId);

        modelBuilder.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Asha Rao", Email = "asha@example.com", IsActive = true, Tier = "Gold", LoyaltyPoints = 0 },
            new Customer { Id = 2, Name = "Ben Carter", Email = "ben@example.com", IsActive = true, Tier = "Standard", LoyaltyPoints = 0 },
            new Customer { Id = 3, Name = "Chen Li", Email = "chen@example.com", IsActive = false, Tier = "Silver", LoyaltyPoints = 0 });

        modelBuilder.Entity<Product>().HasData(
            new Product { Id = 1, Sku = "KB-001", Name = "Mechanical Keyboard", UnitPrice = 25.00m, StockQuantity = 4, IsActive = true },
            new Product { Id = 2, Sku = "HUB-002", Name = "USB-C Hub", UnitPrice = 40.00m, StockQuantity = 50, IsActive = true },
            new Product { Id = 3, Sku = "ARM-003", Name = "Monitor Arm", UnitPrice = 120.00m, StockQuantity = 10, IsActive = true },
            new Product { Id = 4, Sku = "MS-004", Name = "Old Mouse", UnitPrice = 15.00m, StockQuantity = 100, IsActive = false });

        modelBuilder.Entity<Coupon>().HasData(
            new Coupon { Id = 1, Code = "SAVE10", PercentOff = 10m, MinimumOrderAmount = 50m, ExpiresAtUtc = new DateTime(2099, 12, 31, 0, 0, 0, DateTimeKind.Utc), IsActive = true, TimesUsed = 0 },
            new Coupon { Id = 2, Code = "EXPIRED5", PercentOff = 5m, MinimumOrderAmount = 0m, ExpiresAtUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true, TimesUsed = 0 },
            new Coupon { Id = 3, Code = "BIG20", PercentOff = 20m, MinimumOrderAmount = 500m, ExpiresAtUtc = new DateTime(2099, 12, 31, 0, 0, 0, DateTimeKind.Utc), IsActive = true, TimesUsed = 0, MaxUses = 100 });
    }
}
