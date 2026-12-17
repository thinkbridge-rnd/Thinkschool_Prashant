using ChangeTracking.Demo;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ChangeTracking.Tests;

/// <summary>
/// Pins down the change-tracker behaviours the demo shows, so they are facts, not console output.
/// One in-memory SQLite database per test class instance (xUnit creates one instance per test).
/// </summary>
public sealed class ChangeTrackerBehaviourTests : IDisposable
{
    readonly SqliteConnection _connection = new("Data Source=:memory:");
    readonly DbContextOptions<ShopContext> _options;

    public ChangeTrackerBehaviourTests()
    {
        _connection.Open(); // in-memory SQLite lives as long as this connection is open
        _options = new DbContextOptionsBuilder<ShopContext>().UseSqlite(_connection).Options;
        using var db = NewContext();
        db.Database.EnsureCreated();
        Database.Seed(db);
    }

    public void Dispose() => _connection.Dispose();

    ShopContext NewContext() => new(_options);

    [Fact]
    public void Tracking_query_returns_the_same_instance_for_the_same_key()
    {
        using var db = NewContext();
        var a = db.Customers.Single(c => c.Id == 1);
        var b = db.Customers.Single(c => c.Id == 1);

        Assert.Same(a, b);
        Assert.Single(db.ChangeTracker.Entries());
    }

    [Fact]
    public void Tracking_query_does_not_overwrite_an_already_tracked_entity()
    {
        using var db = NewContext();
        var a = db.Customers.Single(c => c.Id == 1);
        a.Name = "in memory";

        var again = db.Customers.Single(c => c.Id == 1);

        Assert.Equal("in memory", again.Name);
    }

    [Fact]
    public void AsNoTracking_returns_new_instances_and_tracks_nothing()
    {
        using var db = NewContext();
        var a = db.Customers.AsNoTracking().Single(c => c.Id == 1);
        var b = db.Customers.AsNoTracking().Single(c => c.Id == 1);

        Assert.NotSame(a, b);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public void Ten_thousand_row_read_tracks_every_row_only_when_tracking()
    {
        using (var db = NewContext())
        {
            Assert.Equal(Database.OrderCount, ReadQueries.Tracking(db).Count);
            Assert.Equal(Database.OrderCount, db.ChangeTracker.Entries().Count());
        }
        using (var db = NewContext())
        {
            Assert.Equal(Database.OrderCount, ReadQueries.NoTracking(db).Count);
            Assert.Empty(db.ChangeTracker.Entries());
        }
    }

    [Theory]
    [InlineData("tracking", Database.CustomerCount)]
    [InlineData("no-tracking", Database.OrderCount)]       // one Customer object per row: no identity resolution
    [InlineData("no-tracking-ir", Database.CustomerCount)] // identity resolution without tracking
    public void Include_customer_instance_count_depends_on_identity_resolution(string variant, int expectedCustomerObjects)
    {
        using var db = NewContext();
        var orders = variant switch
        {
            "tracking" => ReadQueries.TrackingWithCustomer(db),
            "no-tracking" => ReadQueries.NoTrackingWithCustomer(db),
            _ => ReadQueries.NoTrackingWithIdentityResolution(db),
        };

        var customerObjects = orders.Select(o => o.Customer).Distinct(ReferenceEqualityComparer.Instance).Count();

        Assert.Equal(expectedCustomerObjects, customerObjects);
        Assert.Equal(variant == "tracking" ? Database.OrderCount + Database.CustomerCount : 0, db.ChangeTracker.Entries().Count());
    }

    [Fact]
    public void Dto_projection_is_not_tracked_but_an_entity_inside_a_projection_is()
    {
        using (var db = NewContext())
        {
            _ = db.Orders.Take(5).Select(o => new OrderRow(o.Id, o.Customer.Name, o.PlacedAt, o.Total, o.Status)).ToList();
            Assert.Empty(db.ChangeTracker.Entries());
        }
        using (var db = NewContext())
        {
            _ = db.Orders.Take(5).Select(o => new { Order = o, o.Customer.Name }).ToList();
            Assert.Equal(5, db.ChangeTracker.Entries().Count());
        }
    }

    [Fact]
    public void Find_serves_a_tracked_entity_without_a_database_round_trip()
    {
        var counter = new CommandCounter();
        using var db = new ShopContext(new DbContextOptionsBuilder<ShopContext>(_options).AddInterceptors(counter).Options);
        var loaded = db.Customers.Single(c => c.Id == 1);
        var before = counter.Count;

        var found = db.Customers.Find(1);

        Assert.Same(loaded, found);
        Assert.Equal(before, counter.Count);
    }

    [Fact]
    public void Changes_to_a_no_tracking_entity_are_not_saved()
    {
        using (var db = NewContext())
        {
            var c = db.Customers.AsNoTracking().Single(x => x.Id == 2);
            c.Email = "changed@example.test";
            Assert.Equal(0, db.SaveChanges());
        }
        using (var db = NewContext())
        {
            Assert.NotEqual("changed@example.test", db.Customers.Single(x => x.Id == 2).Email);
        }
    }

    [Fact]
    public void Changes_to_a_tracked_entity_are_saved()
    {
        using (var db = NewContext())
        {
            var c = db.Customers.Single(x => x.Id == 3);
            c.Email = "changed@example.test";
            Assert.Equal(1, db.SaveChanges());
        }
        using (var db = NewContext())
        {
            Assert.Equal("changed@example.test", db.Customers.AsNoTracking().Single(x => x.Id == 3).Email);
        }
    }

    [Fact]
    public void Attaching_a_second_instance_with_a_tracked_key_throws()
    {
        using var db = NewContext();
        _ = db.Customers.Single(x => x.Id == 4);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            db.Customers.Update(new Customer { Id = 4, Name = "dto", Email = "dto@example.test" }));
        Assert.Contains("already being tracked", ex.Message);
    }

    [Fact]
    public void NoTracking_default_with_AsTracking_opt_in()
    {
        var options = new DbContextOptionsBuilder<ShopContext>(_options)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options;
        using var db = new ShopContext(options);

        db.Orders.Take(10).ToList();
        Assert.Empty(db.ChangeTracker.Entries());

        db.Orders.Take(10).AsTracking().ToList();
        Assert.Equal(10, db.ChangeTracker.Entries().Count());
    }

    [Fact]
    public void ExecuteUpdate_bypasses_the_tracker_until_Reload()
    {
        using var db = NewContext();
        var c = db.Customers.Single(x => x.Id == 5);
        var originalName = c.Name;

        // EF Core 10: a regular block lambda, so setters can be conditional.
        var rows = db.Customers.Where(x => x.Id == 5).ExecuteUpdate(s =>
        {
            s.SetProperty(x => x.Name, "bulk");
            if (c.Email.Length > 0) s.SetProperty(x => x.Email, "bulk@example.test");
        });

        Assert.Equal(1, rows);
        Assert.Equal(originalName, c.Name);                                   // stale
        Assert.Equal(originalName, db.Customers.Single(x => x.Id == 5).Name); // still stale: identity resolution
        db.Entry(c).Reload();
        Assert.Equal("bulk", c.Name);
        Assert.Equal("bulk@example.test", c.Email);
    }
}
