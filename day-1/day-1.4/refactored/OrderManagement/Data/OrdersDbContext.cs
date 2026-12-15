using Microsoft.EntityFrameworkCore;
using OrderManagement.Models;

namespace OrderManagement.Data;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderAudit> OrderAudits => Set<OrderAudit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(e =>
        {
            e.ToTable("Customers");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.Tier).HasMaxLength(20);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.ToTable("Products");
            e.HasIndex(x => x.Sku).IsUnique();
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.StockQuantity).IsConcurrencyToken();
        });

        modelBuilder.Entity<Coupon>(e =>
        {
            e.ToTable("Coupons");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.PercentOff).HasPrecision(5, 2);
            e.Property(x => x.MinimumOrderAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.Property(x => x.Status).HasMaxLength(30);
            e.Property(x => x.ShippingMethod).HasMaxLength(20);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.Discount).HasPrecision(18, 2);
            e.Property(x => x.ShippingCost).HasPrecision(18, 2);
            e.Property(x => x.Tax).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Audits).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderItem>(e =>
        {
            e.ToTable("OrderItems");
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.LineDiscount).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
        });

        modelBuilder.Entity<OrderAudit>(e =>
        {
            e.ToTable("OrderAudits");
            e.Property(x => x.Action).HasMaxLength(50);
        });

        Seed(modelBuilder);
    }

    // Same seed data as the original app, so both can be compared request for request.
    private static void Seed(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Asha Rao", Email = "asha@example.com", IsActive = true, Tier = CustomerTiers.Gold },
            new Customer { Id = 2, Name = "Ben Carter", Email = "ben@example.com", IsActive = true, Tier = CustomerTiers.Standard },
            new Customer { Id = 3, Name = "Chen Li", Email = "chen@example.com", IsActive = false, Tier = CustomerTiers.Silver });

        modelBuilder.Entity<Product>().HasData(
            new Product { Id = 1, Sku = "KB-001", Name = "Mechanical Keyboard", UnitPrice = 25.00m, StockQuantity = 4, IsActive = true },
            new Product { Id = 2, Sku = "HUB-002", Name = "USB-C Hub", UnitPrice = 40.00m, StockQuantity = 50, IsActive = true },
            new Product { Id = 3, Sku = "ARM-003", Name = "Monitor Arm", UnitPrice = 120.00m, StockQuantity = 10, IsActive = true },
            new Product { Id = 4, Sku = "MS-004", Name = "Old Mouse", UnitPrice = 15.00m, StockQuantity = 100, IsActive = false });

        modelBuilder.Entity<Coupon>().HasData(
            new Coupon { Id = 1, Code = "SAVE10", PercentOff = 10m, MinimumOrderAmount = 50m, ExpiresAtUtc = new DateTime(2099, 12, 31, 0, 0, 0, DateTimeKind.Utc), IsActive = true },
            new Coupon { Id = 2, Code = "EXPIRED5", PercentOff = 5m, MinimumOrderAmount = 0m, ExpiresAtUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true },
            new Coupon { Id = 3, Code = "BIG20", PercentOff = 20m, MinimumOrderAmount = 500m, ExpiresAtUtc = new DateTime(2099, 12, 31, 0, 0, 0, DateTimeKind.Utc), IsActive = true, MaxUses = 100 });
    }
}
