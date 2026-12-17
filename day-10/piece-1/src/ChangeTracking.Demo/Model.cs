using Microsoft.EntityFrameworkCore;

namespace ChangeTracking.Demo;

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public List<Order> Orders { get; set; } = [];
}

public sealed class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public DateTime PlacedAt { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "";
    public string ShippingAddress { get; set; } = "";
}

/// <summary>A read model: what a list screen or an API response actually needs.</summary>
public sealed record OrderRow(int Id, string CustomerName, DateTime PlacedAt, decimal Total, string Status);

public sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Customer>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(100);
            e.Property(c => c.Email).HasMaxLength(200);
        });

        b.Entity<Order>(e =>
        {
            e.Property(o => o.Total).HasPrecision(18, 2);
            e.Property(o => o.Status).HasMaxLength(20);
            e.Property(o => o.ShippingAddress).HasMaxLength(200);
            e.HasIndex(o => o.CustomerId);
        });
    }
}
