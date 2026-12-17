using BenchmarkDotNet.Running;
using QuotesApi.Benchmarks.Benchmarks;
using QuotesApi.Benchmarks.Demos;

// dotnet run -c Release -- demo    -> change tracker demo + quick measure
// dotnet run -c Release -- bench   -> BenchmarkDotNet (exact time + memory)

var mode = args.Length > 0 ? args[0] : "demo";

if (mode == "bench")
{
    BenchmarkRunner.Run<QuoteBenchmark>();
}
else
{
    ChangeTrackerDemo.Run();
}
