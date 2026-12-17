using BenchmarkDotNet.Attributes;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Benchmarks.Data;
using QuotesApi.Models;

namespace QuotesApi.Benchmarks.Benchmarks;

// [MemoryDiagnoser] adds the "Allocated" column (memory used per run).
[MemoryDiagnoser]
public class QuoteBenchmark
{
    [GlobalSetup]
    public void CheckData()
    {
        using var db = BenchmarkDbContextFactory.Create();
        var count = db.Quotes.Count();
        if (count < 10_000)
            throw new InvalidOperationException(
                $"Found {count} quotes. Run sql/01-seed-benchmark-data.sql first (needs 10,000 rows).");
    }

    // Variant 1: WITH tracking (EF Core default).
    // EF remembers every one of the 10,000 quotes so it could save changes later.
    [Benchmark(Baseline = true)]
    public List<Quote> WithTracking()
    {
        using var db = BenchmarkDbContextFactory.Create();
        return db.Quotes.Take(10_000).ToList();
    }

    // Variant 2: WITHOUT tracking.
    // EF only reads the rows into objects and forgets them.
    [Benchmark]
    public List<Quote> WithAsNoTracking()
    {
        using var db = BenchmarkDbContextFactory.Create();
        return db.Quotes.AsNoTracking().Take(10_000).ToList();
    }
}
