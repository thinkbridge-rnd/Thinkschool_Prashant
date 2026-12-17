using System.Diagnostics;

namespace ChangeTracking.Demo;

/// <summary>
/// `dotnet run -c Release -- measure`: a fast, dependency-free measurement (Stopwatch + allocated bytes).
/// Good for a quick look. Use `bench` (BenchmarkDotNet) for the numbers you paste.
/// Each iteration uses a fresh DbContext, like one web request would.
/// Queries are synchronous so all allocations happen on this thread and
/// GC.GetAllocatedBytesForCurrentThread() sees them all.
/// </summary>
public static class QuickMeasure
{
    const int Warmup = 3;
    const int Iterations = 15;

    public static void Run()
    {
        var options = Database.Options();
        Database.Reset(options);

        Console.WriteLine($"Provider: {Database.Provider}   rows: {Database.OrderCount:N0} orders / {Database.CustomerCount} customers   " +
                          $"iterations: {Iterations} (+{Warmup} warm-up)   .NET {Environment.Version}");
        Console.WriteLine();
        Console.WriteLine($"{"Variant",-40} {"Median ms",10} {"Min ms",8} {"Allocated",12} {"Tracked",8} {"Gen0",5} {"Gen1",5} {"Gen2",5}");
        Console.WriteLine(new string('-', 98));

        var baseline = Measure("Tracking        db.Orders.ToList()", ReadQueries.Tracking);
        var noTracking = Measure("AsNoTracking    db.Orders.AsNoTracking()", ReadQueries.NoTracking);
        Measure("Include + Tracking", ReadQueries.TrackingWithCustomer);
        Measure("Include + AsNoTracking", ReadQueries.NoTrackingWithCustomer);
        Measure("Include + AsNoTrackingWithIdentityRes.", ReadQueries.NoTrackingWithIdentityResolution);
        Measure("Projection to OrderRow (DTO)", ReadQueries.Projection);

        Console.WriteLine();
        Console.WriteLine($"AsNoTracking vs Tracking (10k orders): time {Pct(noTracking.MedianMs, baseline.MedianMs)}, " +
                          $"allocations {Pct(noTracking.Bytes, baseline.Bytes)} " +
                          $"({Mb(baseline.Bytes)} -> {Mb(noTracking.Bytes)}).");

        Result Measure<T>(string label, Func<ShopContext, List<T>> query)
        {
            // Warm-up also tells us how many entries end up tracked. Counting is kept OUT of the timed runs:
            // ChangeTracker.Entries() runs DetectChanges and allocates, which would skew the tracking numbers.
            var tracked = 0;
            for (var i = 0; i < Warmup; i++) tracked = RunOnce(query, countTracked: true);

            var times = new double[Iterations];
            long bytes = 0;
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);

            for (var i = 0; i < Iterations; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                var before = GC.GetAllocatedBytesForCurrentThread();
                var sw = Stopwatch.StartNew();
                RunOnce(query, countTracked: false);
                sw.Stop();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                times[i] = sw.Elapsed.TotalMilliseconds;
            }

            // Our own forced GC.Collect() calls count as gen0/1/2 too (2 per iteration); subtract them.
            int forced = Iterations * 2;
            Array.Sort(times);
            var r = new Result(times[Iterations / 2], times[0], bytes / Iterations);
            Console.WriteLine($"{label,-40} {r.MedianMs,10:F1} {r.MinMs,8:F1} {Mb(r.Bytes),12} {tracked,8:N0} " +
                              $"{GC.CollectionCount(0) - g0 - forced,5} {GC.CollectionCount(1) - g1 - forced,5} {GC.CollectionCount(2) - g2 - forced,5}");
            return r;
        }

        int RunOnce<T>(Func<ShopContext, List<T>> query, bool countTracked)
        {
            using var db = new ShopContext(options);
            var list = query(db);
            if (list.Count != Database.OrderCount) throw new InvalidOperationException($"expected {Database.OrderCount} rows, got {list.Count}");
            return countTracked ? db.ChangeTracker.Entries().Count() : 0;
        }
    }

    record Result(double MedianMs, double MinMs, long Bytes);

    static string Mb(long bytes) => $"{bytes / 1024.0 / 1024.0:F2} MB";

    static string Pct(double value, double baseline) => $"{(value - baseline) / baseline * 100:+0;-0}%";
}
