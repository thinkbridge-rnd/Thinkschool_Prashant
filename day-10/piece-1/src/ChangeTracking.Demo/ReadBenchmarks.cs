using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Microsoft.EntityFrameworkCore;

namespace ChangeTracking.Demo;

/// <summary>
/// `dotnet run -c Release -- bench`: the numbers to paste.
/// [MemoryDiagnoser] adds "Allocated" (bytes per operation) and Gen0/1/2 collections per 1,000 operations.
/// Each operation = new DbContext + read all 10,000 orders, which is what one request would do.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class ReadBenchmarks
{
    DbContextOptions<ShopContext> _options = null!;

    [GlobalSetup]
    public void Setup()
    {
        _options = Database.Options();
        Database.Reset(_options);
    }

    // ---- the exercise: 10k entity rows, tracked vs not tracked ----

    [Benchmark(Baseline = true), BenchmarkCategory("1. Orders (10k rows)")]
    public int Tracking()
    {
        using var db = new ShopContext(_options);
        return ReadQueries.Tracking(db).Count;
    }

    [Benchmark, BenchmarkCategory("1. Orders (10k rows)")]
    public int AsNoTracking()
    {
        using var db = new ShopContext(_options);
        return ReadQueries.NoTracking(db).Count;
    }

    [Benchmark, BenchmarkCategory("1. Orders (10k rows)")]
    public int Projection_Dto()
    {
        using var db = new ShopContext(_options);
        return ReadQueries.Projection(db).Count;
    }

    // ---- graph read: where identity resolution matters ----

    [Benchmark(Baseline = true), BenchmarkCategory("2. Orders + Customer (10k rows, 100 customers)")]
    public int Include_Tracking()
    {
        using var db = new ShopContext(_options);
        return ReadQueries.TrackingWithCustomer(db).Count;
    }

    [Benchmark, BenchmarkCategory("2. Orders + Customer (10k rows, 100 customers)")]
    public int Include_AsNoTracking()
    {
        using var db = new ShopContext(_options);
        return ReadQueries.NoTrackingWithCustomer(db).Count;
    }

    [Benchmark, BenchmarkCategory("2. Orders + Customer (10k rows, 100 customers)")]
    public int Include_AsNoTrackingWithIdentityResolution()
    {
        using var db = new ShopContext(_options);
        return ReadQueries.NoTrackingWithIdentityResolution(db).Count;
    }
}
