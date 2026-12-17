using Microsoft.EntityFrameworkCore;

namespace ChangeTracking.Demo;

/// <summary>
/// `dotnet run -- demo`: each section makes one change-tracker behaviour visible.
/// A <see cref="CommandCounter"/> shows when EF actually talks to the database.
/// </summary>
public static class ConceptDemos
{
    public static void RunAll()
    {
        var options = Database.Options();
        Database.Reset(options);

        IdentityResolution();
        IdentityResolutionOnAGraph();
        WhatIsTrackedAndWhatIsNot();
        EntityStates();
        TheBite_NoTrackingChangesAreLost();
        TheBite_SecondInstanceWithSameKey();
        DefaultNoTrackingContext();
        EfCore10_ExecuteUpdateBypassesTheTracker();
    }

    // 1 -------------------------------------------------------------------------------------------
    static void IdentityResolution()
    {
        Section("1. Identity resolution: one context, one key => one object");
        var counter = new CommandCounter();
        using var db = new ShopContext(Database.Options(counter));

        var a = db.Customers.Single(c => c.Id == 1);
        var b = db.Customers.Single(c => c.Id == 1);
        Line($"tracked:     ReferenceEquals(a, b) = {ReferenceEquals(a, b)}   SQL commands = {counter.Count}   tracked entries = {db.ChangeTracker.Entries().Count()}");
        Line("             -> the 2nd query still went to the DB, but EF handed back the instance it already had.");

        // The surprising part: the tracked instance WINS over fresh database values.
        a.Name = "Edited in memory (not saved)";
        var c = db.Customers.Single(x => x.Id == 1);
        Line($"re-query after in-memory edit: Name = \"{c.Name}\"");
        Line("             -> the DB row still says 'Customer 001', but a tracked query does not overwrite tracked entities.");

        var found = db.Customers.Find(1);
        Line($"Find(1):     same instance = {ReferenceEquals(found, a)}   SQL commands still = {counter.Count} (Find checks the tracker first, no round-trip)");

        using var db2 = new ShopContext(Database.Options());
        var x1 = db2.Customers.AsNoTracking().Single(c => c.Id == 1);
        var x2 = db2.Customers.AsNoTracking().Single(c => c.Id == 1);
        Line($"AsNoTracking: ReferenceEquals(x1, x2) = {ReferenceEquals(x1, x2)}   tracked entries = {db2.ChangeTracker.Entries().Count()}");
    }

    // 2 -------------------------------------------------------------------------------------------
    static void IdentityResolutionOnAGraph()
    {
        Section("2. Identity resolution on a graph: 10,000 orders, each with its Customer (100 customers)");
        Report("Include, tracked", ReadQueries.TrackingWithCustomer);
        Report("Include, AsNoTracking", ReadQueries.NoTrackingWithCustomer);
        Report("Include, AsNoTrackingWithIdentityResolution", ReadQueries.NoTrackingWithIdentityResolution);
        Line("-> AsNoTracking on a graph duplicates shared rows: 10,000 Customer objects for 100 customers.");

        static void Report(string label, Func<ShopContext, List<Order>> query)
        {
            using var db = new ShopContext(Database.Options());
            var orders = query(db);
            var distinctCustomers = orders.Select(o => o.Customer).Distinct(ReferenceEqualityComparer.Instance).Count();
            Line($"{label,-45} orders = {orders.Count,6:N0}   Customer objects = {distinctCustomers,6:N0}   tracked entries = {db.ChangeTracker.Entries().Count(),6:N0}");
        }
    }

    // 3 -------------------------------------------------------------------------------------------
    static void WhatIsTrackedAndWhatIsNot()
    {
        Section("3. What gets tracked: entity types yes, anything else no");

        Probe("db.Orders.Take(5)                                   (entities)",
            db => db.Orders.Take(5).ToList());
        Probe("db.Orders.Take(5).Select(o => new OrderRow(...))    (DTO)",
            db => db.Orders.Take(5).Select(o => new OrderRow(o.Id, o.Customer.Name, o.PlacedAt, o.Total, o.Status)).ToList());
        Probe("db.Orders.Take(5).Select(o => new { o.Id, o.Total }) (anonymous scalars)",
            db => db.Orders.Take(5).Select(o => new { o.Id, o.Total }).ToList());
        Probe("db.Orders.Take(5).Select(o => new { Order = o, o.Customer.Name }) (entity INSIDE a projection)",
            db => db.Orders.Take(5).Select(o => new { Order = o, o.Customer.Name }).ToList());
        Probe("db.Orders.Take(5).AsNoTracking()                    (entities, opted out)",
            db => db.Orders.Take(5).AsNoTracking().ToList());
        Line("-> an entity inside an anonymous type is still tracked: projecting is not automatically 'no tracking'.");

        static void Probe(string label, Action<ShopContext> query)
        {
            using var db = new ShopContext(Database.Options());
            query(db);
            Line($"{label,-100} tracked entries = {db.ChangeTracker.Entries().Count()}");
        }
    }

    // 4 -------------------------------------------------------------------------------------------
    static void EntityStates()
    {
        Section("4. Entity states: what SaveChanges will do is decided by the tracker");
        using var db = new ShopContext(Database.Options());

        var loaded = db.Orders.OrderBy(o => o.Id).First();                  // Unchanged
        var edited = db.Orders.OrderBy(o => o.Id).Skip(1).First();
        edited.Status = "Refunded";                                         // Modified (found by DetectChanges)
        var removed = db.Orders.OrderBy(o => o.Id).Skip(2).First();
        db.Orders.Remove(removed);                                          // Deleted
        var added = new Order { CustomerId = 1, PlacedAt = DateTime.UtcNow, Total = 9.99m, Status = "Placed", ShippingAddress = "New" };
        db.Orders.Add(added);                                               // Added
        var stranger = new Order { Id = 999_999, Status = "Never attached" }; // Detached: the context has never seen it

        foreach (var (name, entity) in new (string, Order)[] { ("loaded", loaded), ("edited", edited), ("removed", removed), ("added", added), ("stranger", stranger) })
            Line($"{name,-9} -> {db.Entry(entity).State}");

        var modifiedProps = db.Entry(edited).Properties.Where(p => p.IsModified).Select(p => $"{p.Metadata.Name}: '{p.OriginalValue}' -> '{p.CurrentValue}'");
        Line($"edited's modified properties: {string.Join(", ", modifiedProps)}   (from the original-value snapshot)");
        Line("(not saved; the context is disposed)");
    }

    // 5 -------------------------------------------------------------------------------------------
    static void TheBite_NoTrackingChangesAreLost()
    {
        Section("5. The bite: editing an AsNoTracking entity and calling SaveChanges does nothing");
        using (var db = new ShopContext(Database.Options()))
        {
            var c = db.Customers.AsNoTracking().Single(x => x.Id == 2);
            c.Email = "changed@example.test";
            Line($"no tracking: SaveChanges() wrote {db.SaveChanges()} row(s)   <- silently lost");

            db.Customers.Update(c); // attach + mark EVERY column Modified
            Line($"after Update(c): SaveChanges() wrote {db.SaveChanges()} row(s)   (but the UPDATE sets all columns, not just Email)");
        }
        using (var db = new ShopContext(Database.Options()))
        {
            var c = db.Customers.Single(x => x.Id == 3);
            c.Email = "changed@example.test";
            Line($"tracked:     SaveChanges() wrote {db.SaveChanges()} row(s)   (UPDATE only sets Email)");
        }
    }

    // 6 -------------------------------------------------------------------------------------------
    static void TheBite_SecondInstanceWithSameKey()
    {
        Section("6. The bite: a second object with an already-tracked key");
        using var db = new ShopContext(Database.Options());
        _ = db.Customers.Single(x => x.Id == 4); // now tracked
        try
        {
            db.Customers.Update(new Customer { Id = 4, Name = "From an API request", Email = "x@example.test" });
            Line("no exception (unexpected)");
        }
        catch (InvalidOperationException ex)
        {
            Line($"InvalidOperationException: {ex.Message.Split('.')[0]}.");
            Line("-> typical in web apps: load to validate (tracked), then Update(dtoMappedToEntity). Load with AsNoTracking, or edit the loaded instance.");
        }
    }

    // 7 -------------------------------------------------------------------------------------------
    static void DefaultNoTrackingContext()
    {
        Section("7. Read-mostly context: make NoTracking the default, opt in with AsTracking()");
        var options = new DbContextOptionsBuilder<ShopContext>(Database.Options())
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        using var db = new ShopContext(options);
        db.Orders.Take(100).ToList();
        Line($"default query:      tracked entries = {db.ChangeTracker.Entries().Count()}");
        db.Orders.Take(100).AsTracking().ToList();
        Line($"with .AsTracking(): tracked entries = {db.ChangeTracker.Entries().Count()}");
    }

    // 8 -------------------------------------------------------------------------------------------
    static void EfCore10_ExecuteUpdateBypassesTheTracker()
    {
        Section("8. EF Core 10: ExecuteUpdate with a regular lambda, and it never touches the tracker");
        using var db = new ShopContext(Database.Options());
        var c = db.Customers.Single(x => x.Id == 5);
        var alsoRenameEmail = true; // EF 10: setters can be added conditionally inside a normal block lambda

        var rows = db.Customers.Where(x => x.Id == 5).ExecuteUpdate(s =>
        {
            s.SetProperty(x => x.Name, "Renamed by ExecuteUpdate");
            if (alsoRenameEmail) s.SetProperty(x => x.Email, "bulk@example.test");
        });

        Line($"ExecuteUpdate changed {rows} row in the DB, in one UPDATE statement, without loading anything");
        Line($"tracked instance still says:     Name = \"{c.Name}\"   state = {db.Entry(c).State}");
        Line($"tracked re-query still says:     Name = \"{db.Customers.Single(x => x.Id == 5).Name}\"   (identity resolution keeps the stale object)");
        db.Entry(c).Reload();
        Line($"after db.Entry(c).Reload():      Name = \"{c.Name}\"");
    }

    static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        Console.WriteLine(new string('-', title.Length));
    }

    static void Line(string text) => Console.WriteLine("  " + text);
}
