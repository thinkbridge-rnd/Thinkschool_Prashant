using BenchmarkDotNet.Running;
using ChangeTracking.Demo;

// Usage (from day-10/piece-1):
//   dotnet run -c Release --project src/ChangeTracking.Demo -- demo      concept walkthrough
//   dotnet run -c Release --project src/ChangeTracking.Demo -- measure   quick Stopwatch + allocation table (~10 s)
//   dotnet run -c Release --project src/ChangeTracking.Demo -- bench     BenchmarkDotNet + MemoryDiagnoser (a few minutes)
//   extra args after `bench` go to BenchmarkDotNet, e.g.  -- bench --filter *Orders* --job short
// Provider: SQLite by default; set DAY10_PROVIDER=sqlserver (and optionally DAY10_SQLSERVER) for SQL Server.

var mode = args.FirstOrDefault()?.ToLowerInvariant() ?? "demo";
var rest = args.Skip(1).ToArray();

Console.WriteLine($"EF Core change tracker demo | mode: {mode} | provider: {Database.Provider}");

switch (mode)
{
    case "demo":
        ConceptDemos.RunAll();
        break;
    case "measure":
        QuickMeasure.Run();
        break;
    case "bench":
        BenchmarkRunner.Run<ReadBenchmarks>(args: rest);
        break;
    default:
        Console.Error.WriteLine("Unknown mode. Use: demo | measure | bench");
        return 1;
}

return 0;
