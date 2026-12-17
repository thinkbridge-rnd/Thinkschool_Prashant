# Day 10 Piece 1: EF Core change tracker + AsNoTracking

> EF Core's change tracker is invisible until it bites you. Demonstrate identity resolution, when entities are tracked vs not, and the read-path win of `AsNoTracking()`. Measure allocations/time on a 10k-row read with and without tracking.

**Exercise:** paste the two query variants, the timing/allocation difference, and one line on when you would NOT use `AsNoTracking`. The answer is [at the bottom](#exercise-answer).

Stack: .NET 10, EF Core 10, SQL Server (local `localhost\SQLEXPRESS`), BenchmarkDotNet.

## Folder structure

```
day-10/piece-1/
├── QuotesApi/                          Web API
│   ├── Controllers/QuotesController.cs   GET = AsNoTracking, PUT = tracking
│   ├── Data/QuotesDbContext.cs
│   ├── Models/Quote.cs
│   ├── Migrations/                       creates the Quotes table
│   ├── appsettings.json                  connection string
│   └── Program.cs                        applies migrations on start
├── QuotesApi.Benchmarks/               Console app
│   ├── Benchmarks/QuoteBenchmark.cs      tracking vs AsNoTracking on 10,000 rows
│   ├── Data/BenchmarkDbContextFactory.cs creates the DbContext
│   ├── Demos/ChangeTrackerDemo.cs        shows how the change tracker behaves
│   ├── Program.cs                        "demo" or "bench"
│   └── QuotesApi.Benchmarks.csproj
├── sql/
│   ├── 01-seed-benchmark-data.sql        inserts 10,000 quotes
│   └── 02-check-record-count.sql         checks there are 10,000
└── QuotesApi.sln
```

## The concept (simple)

**Change tracker.** When you read an entity with EF Core, the `DbContext` remembers it:
- its **state** (`Unchanged`, `Modified`, `Added`, `Deleted`)
- a **copy of its original values**

When you call `SaveChanges()`, EF compares the current values with that copy and writes an `UPDATE` only for what changed. That's why "load → change a property → SaveChanges" just works.

**Identity resolution.** In one `DbContext`, the same Id always gives you **the same object**. Read quote 1 twice and you get one object back, not two.

**Tracked or not tracked?**

| Query | Tracked? |
|---|---|
| `db.Quotes.ToList()` | Yes |
| `db.Quotes.AsNoTracking().ToList()` | No |
| `db.Quotes.Select(q => new { q.Id, q.Author })` | No (not an entity) |

**Why AsNoTracking is faster.** Tracking costs extra memory and CPU **for every row** (an entry, a copy of the values, a lookup). If you only *read* the data, for example to return JSON from a GET endpoint, that work is wasted. `AsNoTracking()` skips it.

**The trap.** If you read with `AsNoTracking()`, change something and call `SaveChanges()`, **nothing is saved** (0 rows) and there is no error.

**EF Core 10.** EF Core 10 is the LTS version that ships with .NET 10. New in it: `ExecuteUpdate` accepts a normal lambda with `if` statements, named query filters, and `LeftJoin`/`RightJoin` in LINQ.

## Steps to run

You need the .NET 10 SDK, SQL Server Express (`localhost\SQLEXPRESS`) and `sqlcmd`. Run these from `day-10\piece-1` in PowerShell.

**1. Build**
```powershell
dotnet build QuotesApi.sln
```

**2. Create the database.** Run the API once; it applies the migration and creates `QuotesDay10` with the `Quotes` table. Stop it with Ctrl+C.
```powershell
dotnet run --project QuotesApi
```
(Or, without starting the API: `dotnet ef database update --project QuotesApi`.)

**3. Insert 10,000 quotes and check them**
```powershell
sqlcmd -S "localhost\SQLEXPRESS" -E -l 60 -i sql\01-seed-benchmark-data.sql
sqlcmd -S "localhost\SQLEXPRESS" -E -l 60 -i sql\02-check-record-count.sql     # expect 10000
```

**4. Run the change tracker demo** (identity resolution, what is tracked, the trap, a quick measure)
```powershell
dotnet run -c Release --project QuotesApi.Benchmarks -- demo
```

**5. Run the benchmark** (about 3 minutes; always `-c Release`)
```powershell
dotnet run -c Release --project QuotesApi.Benchmarks -- bench
```
The results table is printed at the end and saved to `BenchmarkDotNet.Artifacts\results\`.

**Optional: try the API** while step 2 is running:
```powershell
curl.exe http://localhost:5000/api/quotes?take=5      # use the port printed at startup
```

If your SQL Server isn't `localhost\SQLEXPRESS`, change the connection string in `QuotesApi/appsettings.json`, and either set `$env:QUOTES_DB` for the benchmarks or edit `BenchmarkDbContextFactory.cs`.

## My results

**Demo** (`-- demo`):
```
1. Identity resolution
   Tracking:     same object? True
   AsNoTracking: same object? False

2. What gets tracked (reading 100 quotes)
   Normal query:       100 tracked
   AsNoTracking query: 0 tracked
   Select(new {...}):  0 tracked

3. Saving changes
   AsNoTracking + SaveChanges: 0 row(s) saved
   Tracking     + SaveChanges: 1 row(s) saved

4. Quick measure: read 10,000 quotes (average of 10 runs)
   With tracking   :   82.1 ms    10.77 MB allocated
   With AsNoTracking:   27.8 ms     5.15 MB allocated
```

**Benchmark** (`-- bench`; i5-12500H, .NET 10.0.15, SQL Server 2022 Express):

| Method          | Mean     | Error    | StdDev   | Ratio | RatioSD | Gen0      | Gen1     | Gen2     | Allocated | Alloc Ratio |
|---------------- |---------:|---------:|---------:|------:|--------:|----------:|---------:|---------:|----------:|------------:|
| WithTracking    | 27.34 ms | 0.720 ms | 2.090 ms |  1.01 |    0.11 | 1428.5714 | 857.1429 | 428.5714 |  10.64 MB |        1.00 |
| WithoutTracking | 14.53 ms | 0.379 ms | 1.099 ms |  0.53 |    0.06 |  656.2500 | 500.0000 | 156.2500 |   5.17 MB |        0.49 |


## Exercise answer

**The two query variants** ([QuoteBenchmark.cs](QuotesApi.Benchmarks/Benchmarks/QuoteBenchmark.cs)):
```csharp
// 1. With tracking (default)
db.Quotes.Take(10_000).ToList();

// 2. Without tracking
db.Quotes.AsNoTracking().Take(10_000).ToList();
```

**Difference on 10,000 rows:** AsNoTracking took 14.53 ms instead of 27.34 ms (approximately 47% faster) and allocated 5.17 MB instead of 10.64 MB (approximately 51% less memory).

It also resulted in fewer garbage collections across Gen0, Gen1, and Gen2.

**When I would NOT use AsNoTracking:** when I'm going to change the entities and call `SaveChanges()`. The change tracker is what notices the change and writes the `UPDATE`; without it nothing is saved. That is why `PUT /api/quotes/{id}` in [QuotesController.cs](QuotesApi/Controllers/QuotesController.cs) uses a normal tracked query.

## Troubleshooting (things I hit)

- **Timeouts / very slow SQL Server:** check free RAM. With less than about 1 GB free, Windows pages SQL Server out and queries stall. Close other apps and re-run.
- **SQL Server Express sets `AUTO_CLOSE ON` for new databases.** The database shuts down after the last connection closes, which makes timings jump. The seed script turns it off.
