using Microsoft.EntityFrameworkCore;

namespace ChangeTracking.Demo;

/// <summary>
/// The read-path variants that are measured. Each one reads all 10,000 orders.
/// They differ only in what the change tracker has to do.
/// </summary>
public static class ReadQueries
{
    // Variant 1: the default. Every materialised Order gets an EntityEntry, an identity-map
    // lookup/insert and a snapshot of its original values (for DetectChanges later).
    public static List<Order> Tracking(ShopContext db) =>
        db.Orders.ToList();

    // Variant 2: read-only. Rows are materialised straight into objects; nothing is recorded.
    public static List<Order> NoTracking(ShopContext db) =>
        db.Orders.AsNoTracking().ToList();

    // ----- extras, to show the trade-offs around the two variants above -----

    // Graph read, tracked: 10,000 orders + their customer; identity resolution => 100 Customer objects.
    public static List<Order> TrackingWithCustomer(ShopContext db) =>
        db.Orders.Include(o => o.Customer).ToList();

    // Graph read, no tracking: no identity map => a NEW Customer object for every row (10,000 of them).
    public static List<Order> NoTrackingWithCustomer(ShopContext db) =>
        db.Orders.AsNoTracking().Include(o => o.Customer).ToList();

    // Graph read, no tracking but with a throw-away identity map for this query only => 100 Customer objects,
    // and nothing is left in the ChangeTracker afterwards.
    public static List<Order> NoTrackingWithIdentityResolution(ShopContext db) =>
        db.Orders.AsNoTrackingWithIdentityResolution().Include(o => o.Customer).ToList();

    // Projection: never tracked (not entity types), and only the needed columns leave the database.
    public static List<OrderRow> Projection(ShopContext db) =>
        db.Orders
            .Select(o => new OrderRow(o.Id, o.Customer.Name, o.PlacedAt, o.Total, o.Status))
            .ToList();
}
