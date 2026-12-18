# Drop p99 by 10×

Day 11 Task 1 built a slow endpoint (N+1 + missing index). This task fixes it:

- Eliminate the N+1 with a projection, so the endpoint runs **one** SQL query.
- Add the right index: a **covering** index on `Quotes(AuthorId)`.
- Re-measure under the **same load** and compare the execution plans before and after.

## Result

| Metric | Before (`/slow-quotes`) | After (`/fast-quotes`) | Improvement |
|---|---:|---:|---:|
| **P99** | **1.94 s** | **183.28 ms** | **10.6× faster** |
| P95 | 351.37 ms | 116.95 ms | 3.0× |
| P50 | 236.16 ms | 18.39 ms | 12.8× |
| Avg | 304.15 ms | 32.27 ms | 9.4× |
| Min | 168.50 ms | 7.25 ms | |
| Max | 2.44 s | 10.02 s * | |
| Requests in 1 minute | 989 | 9,229 | 9.3× more |
| Failed requests | 0 | 0 | |
| SQL statements per request (25 authors) | 26 | 1 | |
| Logical reads per request (25 authors) | ~6,652 pages | 103 pages | ~65× fewer |

Target was ≥10× on P99: **met (1.94 s → 183 ms)**.

\* One request out of 9,229 took 10.02 s. It is a single outlier, probably a pause on this laptop. SQL Server Express here runs short of memory, as seen in Task 1. It does not affect P99, because 1% of 9,229 is about 92 requests.

Raw numbers: [../results/before-slow.json](../results/before-slow.json) and [../results/after-fast.json](../results/after-fast.json).

![Response time before vs after](../images/latency-before-after.svg)

## 1. Same load for before and after

Both runs use the same `load-test.js`, the same database and the same data. Only the endpoint changes.

- 5 virtual users, 1 minute.
- Mixed traffic, the same as Task 1:
  - 95% of requests ask for 25 authors (`?count=25`).
  - 5% (1 in 20) ask for all 200 authors (`?count=200`).
- Data: 200 authors × 100 quotes = 20,000 quotes, in database `QuotesDay11Task2`.
- The API runs with the EF Core SQL log turned off, so the console does not slow the requests down.
- Percentiles are taken from successful (200) responses only, and both runs had 0 failures.

```powershell
k6 run -e ENDPOINT=slow load-test.js    # before
k6 run -e ENDPOINT=fast load-test.js    # after
```

## 2. What we changed

| File | Change | Why |
|---|---|---|
| [Repositories/QuoteRepository.cs](Repositories/QuoteRepository.cs) (line 59) | **New** method `Fast`: one LINQ query with a projection | Removes the N+1: 1 SQL query instead of 1 + N |
| [Repositories/IQuoteRepository.cs](Repositories/IQuoteRepository.cs) (line 15) | Added `Fast` to the interface | So the endpoint can call it |
| [Extensions/QuoteEndpointExtensions.cs](Extensions/QuoteEndpointExtensions.cs) (line 45) | **New** endpoint `GET /api/quotes/fast-quotes?count=N` | Same input and same JSON as `/slow-quotes`, so the two can be compared |
| [Data/QuotesDbContext.cs](Data/QuotesDbContext.cs) (lines 60–70) | Covering index `IX_Quotes_AuthorId_Covering` on `AuthorId` INCLUDE `CreatedAt, OwnerId, Text` | Index Seek instead of a full table scan, and no Key Lookups |
| [Migrations/20261218105440_AddCoveringAuthorIdIndex.cs](Migrations/20261218105440_AddCoveringAuthorIdIndex.cs) | **New** migration: drops `IX_Quotes_AuthorId` if it exists, creates the covering index | Puts the index in the database. Applied automatically when the API starts |
| [appsettings.json](appsettings.json) | Database → `QuotesDay11Task2` | Task 2 has its own database, so Task 1 is not touched |
| [Properties/launchSettings.json](Properties/launchSettings.json) | Port **5159** (Task 1 uses 5158), no browser | Task 1 and Task 2 can run at the same time |
| [load-test.js](load-test.js) | `-e ENDPOINT=slow` or `fast`; saves `../results/<endpoint>.json` | The same load for before and after |
| [../images/](../images/) | Before/after latency chart and plan diagrams (SVG, drawn from the measured data) | The pictures in this README |
| [../results/](../results/) | `beforePlan.png`, `afterPlan.png` (SSMS screenshots), `.sqlplan` files, k6 JSON | The evidence |
| [../sql/](../sql/) | `01-seed.sql`, `02-before-drop-index.sql`, `03-execution-plan.sql`, `04-after-create-index.sql` | Data, the before/after index states and the plans |

`/slow-quotes` is kept unchanged, so the "before" can always be measured again.

## 3. Fix 1: Eliminate the N+1 (projection)

**Before** (Task 1): one query for the authors, then one more query **inside the loop** for every author.

```csharp
var authors = await _context.Authors
    .AsNoTracking()
    .OrderBy(a => a.Name)
    .Take(authorCount)
    .ToListAsync(cancellationToken);                 // 1 query

foreach (var author in authors)                      // + 1 query PER author
{
    var quotes = await _context.Quotes
        .AsNoTracking()
        .Where(q => q.AuthorId == author.Id)
        .ToListAsync(cancellationToken);
    ...
}
```

25 authors means 26 SQL statements, and 200 authors means 201. Each one is a separate round trip to SQL Server.

**After**: one LINQ query. The quotes are part of the projection, not a loop:

```csharp
return await _context.Authors
    .AsNoTracking()
    .OrderBy(a => a.Name)
    .Take(authorCount)
    .Select(a => new AuthorWithQuotes(
        a.Name,
        a.Quotes
            .Select(q => new QuoteResponse(q.Id, a.Name, q.Text, q.CreatedAt, q.OwnerId))
            .ToList()))
    .ToListAsync(cancellationToken);
```

How it works:

- Everything up to `ToListAsync` is **one expression tree**. EF Core translates all of it, including the inner `a.Quotes.Select(...)`, into **one SQL statement**.
- The inner collection becomes an `OUTER APPLY` (a correlated join). SQL Server returns every author with their quotes in one result set, and EF Core groups the rows back into lists.
- Because of the **projection** (`Select` into DTOs), EF reads only the columns the response needs. It doesn't create `Quote` or `Author` entities and doesn't track anything.
- **Same result as before:** I compared the JSON of both endpoints for 25 and for 200 authors. The authors and quotes are identical.

**Why not `Include` with split queries?** `Include(a => a.Quotes).AsSplitQuery()` also removes the N+1, using 2 queries instead of 1 + N. But it loads full `Quote` entities (every column) and then maps them to DTOs in C#. The projection is one query and reads only what the response needs, so it's the better fit here.

**The SQL EF Core now sends** (one statement per request; copied from the log):

```sql
SELECT [a0].[Name], [a0].[Id], [q0].[Id], [q0].[Name], [q0].[Text], [q0].[CreatedAt], [q0].[OwnerId]
FROM (
    SELECT TOP(@p) [a].[Name], [a].[Id]
    FROM [Authors] AS [a]
    ORDER BY [a].[Name]
) AS [a0]
OUTER APPLY (
    SELECT [q].[Id], [a0].[Name], [q].[Text], [q].[CreatedAt], [q].[OwnerId]
    FROM [Quotes] AS [q]
    WHERE [a0].[Id] = [q].[AuthorId]
) AS [q0]
ORDER BY [a0].[Name], [a0].[Id]
```

## 4. Fix 2: The right index (covering index)

**Before:** no index on `Quotes.AuthorId`, only `PK_Quotes` (clustered, on `Id`). To find one author's quotes, SQL Server had to read the whole table.

**After:** in the EF model, [Data/QuotesDbContext.cs](Data/QuotesDbContext.cs):

```csharp
modelBuilder.Entity<Quote>(entity =>
{
    entity.HasIndex(quote => quote.AuthorId)
        .IncludeProperties(quote => new { quote.CreatedAt, quote.OwnerId, quote.Text })
        .HasDatabaseName("IX_Quotes_AuthorId_Covering");
});
```

The migration turns it into:

```sql
CREATE INDEX IX_Quotes_AuthorId_Covering
    ON dbo.Quotes (AuthorId)
    INCLUDE (CreatedAt, OwnerId, [Text]);
```

Why this index:

- **Key = `AuthorId`:** SQL Server can *seek* straight to one author's rows instead of scanning all 20,000.
- **INCLUDE the other columns:** the query also reads `Id`, `Text`, `CreatedAt` and `OwnerId`.
  - `Id` is the clustered key, so it's in every index automatically.
  - The other three are stored in the index leaf, so the index alone answers the query.
  - Without INCLUDE, SQL Server would need a **Key Lookup** into the table for every row (100 per author). With that many lookups it often decides a full scan is cheaper, so a plain `AuthorId` index may not even be used.
- **It replaces the plain FK index** `IX_Quotes_AuthorId`. It has the same key column, so the foreign key is still indexed.
- **The migration is hand-edited in one place:** it uses `DROP INDEX IF EXISTS` for the old index, because Task 1 dropped that index by hand and a plain `DropIndex` would fail.

## 5. Execution plans: before and after

Captured with [../sql/03-execution-plan.sql](../sql/03-execution-plan.sql) (`SET STATISTICS IO/TIME/XML`). The `.sqlplan` files open in SSMS, which draws the plan.

### Before: the per-author query, run 1 + N times per request

Screenshot of the actual plan in SSMS (no index on AuthorId):

![Before plan: Clustered Index Scan](../results/beforePlan.png)

![Before plan explained](../images/plan-before.svg)

Plan file: [../results/before-per-author.sqlplan](../results/before-per-author.sqlplan)

| Item | Value |
|---|---|
| Operator | **Clustered Index Scan** on `PK_Quotes` |
| Rows read | **20,000** (the whole table) |
| Rows returned | 100 (one author) |
| Logical reads | **266 pages** per author |
| Per request (25 authors) | 26 statements, ~6,652 pages |

### After: with the covering index

Screenshot of the actual plan in SSMS for the same per-author query, now with `IX_Quotes_AuthorId_Covering`:

![After plan: Index Seek on the covering index](../results/afterPlan.png)

The Clustered Index Scan (0.016 s) has become an **Index Seek** (0.000 s) on the covering index.

### After: the single query, run once per request

![After plan explained](../images/plan-after.svg)

Plan file: [../results/after-single-query.sqlplan](../results/after-single-query.sqlplan) (25 authors)

| Item | Value |
|---|---|
| Authors | `Top` over `IX_Authors_Name`, which is already in name order, so there is **no Sort** |
| Quotes | **Index Seek** on `IX_Quotes_AuthorId_Covering`, 25 seeks (one per author) |
| Key Lookup | **none** (the index covers every column) |
| Rows returned | 2,500 |
| Logical reads | **103 pages in total** (Quotes 101 + Authors 2) |
| Per request (25 authors) | **1 statement**, 103 pages |

The same per-author query with the new index ([../results/after-per-author.sqlplan](../results/after-per-author.sqlplan)) is an **Index Seek** reading **4 pages** instead of 266. So even the old N+1 code gets faster with the index. The N+1 fix removes the 25 extra round trips on top of that.

## 6. Why P99 dropped by 10×

The P99 is made of the big requests, the ones for all 200 authors:

- **Before:** 201 SQL statements, each one a full scan of 20,000 rows. That's 200 × 266 = ~53,000 page reads and 201 round trips, for one request.
- **After:** 1 SQL statement, 200 index seeks and no lookups.

The typical request (25 authors) went from 26 statements and ~6,652 pages to 1 statement and 103 pages, so P50 dropped too (236 ms → 18 ms). Each request finishes faster, so the same 5 users completed 9.3× more requests in the same minute.

## Steps to run

**Prerequisites:** .NET 10 SDK, SQL Server Express (`localhost\SQLEXPRESS`), `sqlcmd`, k6. Close memory-heavy apps first (Chrome, Edge, extra VS Code windows). If SQL Server stops responding, restart it from an **Administrator** PowerShell: `Restart-Service 'MSSQL$SQLEXPRESS' -Force`.

**1. Start the API** (terminal 1). The first start creates `QuotesDay11Task2` and applies all migrations, including the covering index.

```powershell
cd D:\thinkSchool\day-11\Task-2\QuotesApi
${env:Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command} = "Warning"
dotnet run
```

Wait for `Now listening on: http://localhost:5159`.

**2. Seed the data** (terminal 2, first time only)

```powershell
cd D:\thinkSchool\day-11\Task-2\QuotesApi
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -i ..\sql\01-seed.sql       # 200 / 20000
```

**3. BEFORE: remove the index, then load-test the slow endpoint**

Run the `02` script first. Without it, the covering index is still there and the "before" run measures the N+1 *with* the index, which is much faster and not the real before.

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -i ..\sql\02-before-drop-index.sql   # only PK_Quotes left
curl.exe -s -o NUL -w "%{http_code} %{time_total}s`n" "http://localhost:5159/api/quotes/slow-quotes?count=25"   # warm-up
k6 run -e ENDPOINT=slow load-test.js
```

**4. AFTER: put the covering index back, then load-test the fast endpoint**

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -i ..\sql\04-after-create-index.sql  # IX_Quotes_AuthorId_Covering
curl.exe -s -o NUL -w "%{http_code} %{time_total}s`n" "http://localhost:5159/api/quotes/fast-quotes?count=25"   # warm-up
k6 run -e ENDPOINT=fast load-test.js
```

Compare the two P99 lines. Each k6 run also writes `..\results\slow.json` or `..\results\fast.json`, which the **next** run overwrites. The runs documented above are kept separately in `before-slow.json` and `after-fast.json`.

**5. Execution plans**

Run [../sql/03-execution-plan.sql](../sql/03-execution-plan.sql) in SSMS with **Ctrl+M** (Include Actual Execution Plan), or from the command line:

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11Task2 -E -y 0 -i ..\sql\03-execution-plan.sql
```

Run it after step 3 for the **before** plans, and after step 4 for the **after** plans.

**6. See the SQL** (optional). Stop the API (Ctrl+C) and start it with the SQL log on:

```powershell
Remove-Item Env:\Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command
dotnet run
```

Call `/api/quotes/slow-quotes?count=25` once: the console shows **26** statements. Call `/api/quotes/fast-quotes?count=25` once: it shows **1** statement.
