using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Benchmarks.Data;
using QuotesApi.Models;

namespace QuotesApi.Benchmarks.Demos;

// Shows how the EF Core change tracker behaves. Run with:  dotnet run -c Release -- demo
public static class ChangeTrackerDemo
{
    public static void Run()
    {
        IdentityResolution();
        WhatIsTracked();
        AsNoTrackingLosesChanges();
        QuickMeasure();
    }

    // 1. Identity resolution: in ONE DbContext, the same Id always gives the SAME object.
    private static void IdentityResolution()
    {
        Console.WriteLine("\n1. Identity resolution");

        using (var db = BenchmarkDbContextFactory.Create())
        {
            var first = db.Quotes.First(q => q.Id == 1);
            var second = db.Quotes.First(q => q.Id == 1);
            Console.WriteLine($"   Tracking:     same object? {ReferenceEquals(first, second)}");   // True
        }

        using (var db = BenchmarkDbContextFactory.Create())
        {
            var first = db.Quotes.AsNoTracking().First(q => q.Id == 1);
            var second = db.Quotes.AsNoTracking().First(q => q.Id == 1);
            Console.WriteLine($"   AsNoTracking: same object? {ReferenceEquals(first, second)}");   // False
        }
    }

    // 2. Which queries put entities in the change tracker?
    private static void WhatIsTracked()
    {
        Console.WriteLine("\n2. What gets tracked (reading 100 quotes)");

        using (var db = BenchmarkDbContextFactory.Create())
        {
            db.Quotes.Take(100).ToList();
            Console.WriteLine($"   Normal query:       {db.ChangeTracker.Entries().Count()} tracked");   // 100
        }

        using (var db = BenchmarkDbContextFactory.Create())
        {
            db.Quotes.AsNoTracking().Take(100).ToList();
            Console.WriteLine($"   AsNoTracking query: {db.ChangeTracker.Entries().Count()} tracked");   // 0
        }

        using (var db = BenchmarkDbContextFactory.Create())
        {
            db.Quotes.Take(100).Select(q => new { q.Id, q.Author }).ToList();
            Console.WriteLine($"   Select(new {{...}}):  {db.ChangeTracker.Entries().Count()} tracked");   // 0
        }
    }

    // 3. The trap: changing an AsNoTracking entity and calling SaveChanges saves NOTHING.
    private static void AsNoTrackingLosesChanges()
    {
        Console.WriteLine("\n3. Saving changes");

        using (var db = BenchmarkDbContextFactory.Create())
        {
            var quote = db.Quotes.AsNoTracking().First(q => q.Id == 1);
            quote.Category = "Changed";
            Console.WriteLine($"   AsNoTracking + SaveChanges: {db.SaveChanges()} row(s) saved");   // 0
        }

        using (var db = BenchmarkDbContextFactory.Create())
        {
            var quote = db.Quotes.First(q => q.Id == 1);
            var original = quote.Category;

            quote.Category = "Changed";
            Console.WriteLine($"   Tracking     + SaveChanges: {db.SaveChanges()} row(s) saved");   // 1

            quote.Category = original;   // put the old value back
            db.SaveChanges();
        }
    }

    // 4. A quick timing + memory check on 10,000 rows (use "bench" for exact numbers).
    private static void QuickMeasure()
    {
        Console.WriteLine("\n4. Quick measure: read 10,000 quotes (average of 10 runs)");

        Measure("With tracking   ", db => db.Quotes.Take(10_000).ToList());
        Measure("With AsNoTracking", db => db.Quotes.AsNoTracking().Take(10_000).ToList());
    }

    private static void Measure(string name, Func<QuotesApi.Data.QuotesDbContext, List<Quote>> query)
    {
        // Warm up once so the first-run startup cost is not counted.
        using (var warmup = BenchmarkDbContextFactory.Create()) query(warmup);

        const int runs = 10;
        long totalBytes = 0;
        var stopwatch = new Stopwatch();

        for (var i = 0; i < runs; i++)
        {
            using var db = BenchmarkDbContextFactory.Create();
            var bytesBefore = GC.GetAllocatedBytesForCurrentThread();

            stopwatch.Start();
            query(db);
            stopwatch.Stop();

            totalBytes += GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        }

        var avgMs = stopwatch.Elapsed.TotalMilliseconds / runs;
        var avgMb = totalBytes / runs / 1024.0 / 1024.0;
        Console.WriteLine($"   {name}: {avgMs,6:F1} ms   {avgMb,6:F2} MB allocated");
    }
}
