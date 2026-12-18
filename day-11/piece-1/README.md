# Day 11 Piece 1: Profile a slow endpoint

> Performance day. Add a deliberately slow endpoint to your Week-1 API (e.g. an N+1 over authors→quotes plus a missing index). Profile it: capture p50/p99 under load (use bombardier or k6), the SQL it emits, and the execution plan.

**Starting point:** a copy of the Day 7 Piece 3 `QuotesApi`, the latest version of the Week-1 API. It already has `Authors → Quotes` (`Quote.AuthorId`) and runs on SQL Server.

---

## The idea in 30 seconds

We build an endpoint that is slow for **two separate reasons**, then measure it in three ways:

| Problem | Where it lives | What it costs |
|---|---|---|
| **N+1 queries** | C# code: a query **inside a loop** | 1 query for the authors + 1 query **per author** = **101 round trips** for 100 authors |
| **Missing index** | Database: no index on `Quotes(AuthorId, CreatedAt)` | Every one of those queries **reads the whole Quotes table** (50,000 rows) and sorts it, just to find 3 rows |

| Profiling tool | Answers the question |
|---|---|
| **k6** (load test) | How slow is it for users? **p50** (the typical request) and **p99** (the slowest 1%) under load |
| **SQL log** (EF Core) | What SQL does the endpoint send, and how many statements? |
| **Execution plan** (SQL Server) | Why is each statement slow? Scan or seek, sort, rows read |

Then we fix both problems and measure again.

---

## The concepts

### 1. N+1 queries
```csharp
var authors = await db.Authors.ToListAsync();          // 1 query
foreach (var author in authors)
{
    var latest = await db.Quotes                        // +1 query PER author  -> N more
        .Where(q => q.AuthorId == author.Id)
        .OrderByDescending(q => q.CreatedAt).Take(3)
        .Select(q => q.Text).ToListAsync();
}
```
- With 100 authors that's **1 + 100 = 101 SQL commands** for **one** HTTP request.
- Each command has a fixed cost (network round trip, SQL Server work, EF Core overhead), even when the query itself is tiny. 101 small costs add up.
- It grows with the data: 1,000 authors means 1,001 queries.
- It's easy to miss because the code reads naturally and returns the right answer. You only see it in the SQL log or a trace (Day 5 found one in Jaeger).

**Fix:** ask for everything in **one** query and let the database do the grouping:
```csharp
db.Authors.Select(a => new AuthorLatestQuotesResponse(a.Id, a.Name,
    db.Quotes.Where(q => q.AuthorId == a.Id)
             .OrderByDescending(q => q.CreatedAt).Take(3)
             .Select(q => q.Text).ToList()))
```
EF Core turns this into **1 SQL statement** using `ROW_NUMBER() OVER (PARTITION BY AuthorId ...)`.

### 2. Missing index
A table without a suitable index is like a book without an index page: to find one author's quotes, you read every page.

| | Without `IX_Quotes_AuthorId_CreatedAt` | With it |
|---|---|---|
| How SQL Server finds an author's quotes | **Clustered Index Scan**: reads all 50,000 rows | **Index Seek**: jumps straight to that author |
| How it gets the newest 3 | **Sort** all of that author's rows by `CreatedAt` | Rows are already stored newest-first, so it reads 3 and stops (**Top**) |
| Extra cost of the sort | Needs a **memory grant** (RAM for sorting) | No sort, no memory grant |

The index `(AuthorId ASC, CreatedAt DESC) WHERE IsDeleted = 0` matches the query exactly: filter by author, order by newest, live quotes only.

### 3. p50 and p99 (percentiles)
Sort all request times from fastest to slowest:
- **p50 (median):** half the requests were faster than this. It's the **typical** experience.
- **p99:** 99% were faster, 1% slower. It's the **worst experience most users still see**.

Averages hide problems: one 10-second request among fast ones barely moves the average, but it shows up in p99. Under load the gap between p50 and p99 grows, because requests start **waiting** for each other (connection pool, SQL Server CPU, memory).

### 4. Load testing with k6
k6 simulates many users. `VUS=10` means 10 virtual users, each sending a request, waiting for the answer and sending the next, for 30 seconds. It reports p50, p90, p99, requests per second and failures. The script is [load-tests/latest-quotes.js](load-tests/latest-quotes.js).

### 5. Reading the SQL the API sends
In Development, `appsettings.Development.json` sets `Microsoft.EntityFrameworkCore.Database.Command` to `Debug`, so every SQL statement EF Core runs is printed in the API console as `Executed DbCommand (Xms)`. The **trace ID** at the start of each log line groups all the statements of one HTTP request, which is how we counted 101.

### 6. Execution plans
An execution plan is SQL Server's step-by-step recipe for a query. Things to look for:
- **Scan** (reads everything) vs **Seek** (jumps to the rows)
- **Sort**: expensive and needs memory
- **Logical reads** (`SET STATISTICS IO ON`): 8 KB pages read; lower is better
- The green **"Missing Index"** hint: SQL Server telling you which index it wanted

---

## What changed (and why)

| File | Change | Why |
|---|---|---|
| [QuotesApi/Extensions/AuthorEndpointExtensions.cs](QuotesApi/Extensions/AuthorEndpointExtensions.cs) | **New.** `GET /api/authors/latest-quotes/slow` (N+1) and `GET /api/authors/latest-quotes/fast` (1 query) | The slow endpoint the task asks for, plus the fixed version. Both return **identical JSON** |
| [QuotesApi/Contracts/AuthorLatestQuotesResponse.cs](QuotesApi/Contracts/AuthorLatestQuotesResponse.cs) | **New.** `AuthorId`, `Author`, `LatestQuotes` | Response shape shared by both endpoints |
| [QuotesApi/Program.cs](QuotesApi/Program.cs) | One line: `app.MapAuthorEndpoints();` | Registers the new endpoints |
| [QuotesApi/appsettings.Development.json](QuotesApi/appsettings.Development.json) | Database `QuotesDay7` → **`QuotesDay11`** | Day 11 gets its own database, so Day 7's data and indexes are not touched |
| [QuotesApi/Properties/launchSettings.json](QuotesApi/Properties/launchSettings.json) | `KeyVault__Uri: ""`, `launchBrowser: false` | **Safety.** The User Secrets this project shares with Day 4–7 contain a Key Vault URI, so a normal `dotnet run` would connect to Azure Key Vault and send telemetry to App Insights. A load test must not push thousands of requests' worth of telemetry to Azure. The empty environment variable overrides the secret, so the app logs `Application Insights is off` |
| [sql/01-seed-perf-data.sql](sql/01-seed-perf-data.sql) | **New.** 100 authors × 500 quotes = 50,000 quotes | With little data everything is fast. A missing index only hurts on a big table, and N+1 only hurts with many authors |
| [sql/02-drop-index.sql](sql/02-drop-index.sql) | **New.** Drops `IX_Quotes_AuthorId_CreatedAt` | Creates the "missing index" problem |
| [sql/03-execution-plan.sql](sql/03-execution-plan.sql) | **New.** Runs both endpoints' exact SQL with `STATISTICS IO/TIME/XML` plus the missing-index DMVs | Captures the execution plans |
| [sql/04-add-index.sql](sql/04-add-index.sql) | **New.** Recreates the index exactly as the EF migration defines it | The index fix |
| [load-tests/latest-quotes.js](load-tests/latest-quotes.js) | **New.** k6 script; prints p50/p90/p99 and saves `results/<label>.json` | The load test |
| [run-load-tests.ps1](run-load-tests.ps1) | **New.** Runs all 4 combinations and prints one table | One command for the whole measurement |

No migration was added. The index is part of the EF model (Day 7), and the scripts only switch it off and on in the database to show its effect.

---

## Steps to run

**Prerequisites:** .NET 10 SDK, SQL Server Express (`localhost\SQLEXPRESS`), `sqlcmd`, and **k6**. Install k6 with `winget install k6 --source winget`, or download the zip from <https://github.com/grafana/k6/releases> and use the `k6.exe` inside. **Close heavy apps first**: see [Troubleshooting](#troubleshooting-memory).

All commands below run from `D:\thinkSchool\day-11\piece-1` in PowerShell.

**1. Start the API** (window 1). The first start creates the `QuotesDay11` database through the migrations.
```powershell
cd QuotesApi
dotnet run --launch-profile http
```
Wait for `Now listening on: http://localhost:5235`. Check that it also prints `Application Insights is off`.

**2. Load the data and remove the index** (window 2)
```powershell
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\01-seed-perf-data.sql    # prints 100 / 50000
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\02-drop-index.sql        # only PK_Quotes is left
```

**3. Try both endpoints once** (browser or curl). They must return the same JSON.
```powershell
curl.exe http://localhost:5235/api/authors/latest-quotes/slow
curl.exe http://localhost:5235/api/authors/latest-quotes/fast
```
**This is where you capture the SQL:** look at window 1. The slow call prints 101 `Executed DbCommand` blocks; the fast call prints one.

**4. Capture the execution plans, without the index**
- **SSMS:** open `sql\03-execution-plan.sql`, connect to `QuotesDay11`, press **Ctrl+M** (Include Actual Execution Plan), then run it. Look at the *Execution plan* tab and the *Messages* tab (logical reads).
- **Command line:** `sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -y 0 -i sql\03-execution-plan.sql`

**5. Run the load tests:** all 4 combinations, about 2½ minutes. The script drops and adds the index by itself.
```powershell
.\run-load-tests.ps1                         # if k6 is on PATH
.\run-load-tests.ps1 -K6 C:\tools\k6.exe     # or give the path to k6.exe
```
Or run a single test by hand:
```powershell
k6 run -e VARIANT=slow -e LABEL=slow-no-index load-tests\latest-quotes.js
```
**bombardier alternative** (same idea, one command; `-l` prints the latency percentiles):
```powershell
bombardier -c 10 -d 30s -l http://localhost:5235/api/authors/latest-quotes/slow
```

**6. Capture the execution plans again, with the index** (the script left it in place): repeat step 4 and compare.

**7. Stop the API** with Ctrl+C in window 1.

---

## Results

### The SQL each endpoint emits (captured from the API log)

**Slow endpoint: 101 statements for one request.** Measured with no index and no load: **1,350 ms**, `responded 200 in 1349.8 ms`.
```sql
-- statement 1 of 101: the authors
SELECT [a].[Id], [a].[Name]
FROM [Authors] AS [a]
ORDER BY [a].[Id]

-- statements 2..101: the same query once PER author, only @author_Id changes
SELECT TOP(@p) [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = CAST(0 AS bit) AND [q].[AuthorId] = @author_Id
ORDER BY [q].[CreatedAt] DESC
```
`[q].[IsDeleted] = CAST(0 AS bit)` comes from the soft-delete query filter (`HasQueryFilter`) that Day 7 put on `Quote`.

**Fast endpoint: 1 statement for all authors.**
```sql
SELECT [a].[Id], [a].[Name], [q1].[Text], [q1].[Id]
FROM [Authors] AS [a]
LEFT JOIN (
    SELECT [q0].[Text], [q0].[Id], [q0].[AuthorId], [q0].[CreatedAt]
    FROM (
        SELECT [q].[Text], [q].[Id], [q].[AuthorId],
               ROW_NUMBER() OVER(PARTITION BY [q].[AuthorId] ORDER BY [q].[CreatedAt] DESC) AS [row],
               [q].[CreatedAt]
        FROM [Quotes] AS [q]
        WHERE [q].[IsDeleted] = CAST(0 AS bit)
    ) AS [q0]
    WHERE [q0].[row] <= 3
) AS [q1] ON [a].[Id] = [q1].[AuthorId]
ORDER BY [a].[Id], [q1].[AuthorId], [q1].[CreatedAt] DESC
```
`ROW_NUMBER() ... PARTITION BY AuthorId` numbers each author's quotes newest-first, and `row <= 3` keeps the newest 3. This is the database doing the "per author" loop in one pass.

### p50 / p99 under load (k6, 10 VUs, 30 s each)
*To be filled in by `.\run-load-tests.ps1`. It could not run on my machine; see Troubleshooting.*

| Test | Index | Endpoint | Requests | Req/s | p50 | p99 |
|---|---|---|---:|---:|---:|---:|
| 1 | no | slow (N+1) | | | | |
| 2 | no | fast (1 query) | | | | |
| 3 | yes | slow (N+1) | | | | |
| 4 | yes | fast (1 query) | | | | |

### Execution plans
*To be filled in from `sql\03-execution-plan.sql`, before and after the index.*

| Statement | Without index | With index |
|---|---|---|
| Per-author query (runs 100× per request) | expect: Clustered Index Scan + Sort, Missing Index hint | expect: Index Seek + Top |
| Fast single query | expect: Clustered Index Scan + Sort for `ROW_NUMBER` | expect: Index Scan in index order, no Sort |

---

## Troubleshooting: memory

On my laptop (7.6 GB RAM, about 0.8 GB free with the browser and VS Code open), SQL Server Express was squeezed to **82 MB**. Its pool for query memory grants shrank to **about 7 MB**. Every query that sorts, and both endpoints sort, then waited for memory (wait type **`RESOURCE_SEMAPHORE`**) until the 30-second timeout, and the API returned **500**. Load-test numbers from that state measure the RAM shortage, not the code.

How to check:
```sql
SELECT physical_memory_in_use_kb/1024 AS sql_mem_mb, process_physical_memory_low FROM sys.dm_os_process_memory;
SELECT target_memory_kb/1024 AS grant_pool_mb, waiter_count FROM sys.dm_exec_query_resource_semaphores;
```
If `process_physical_memory_low = 1` or the grant pool is only a few MB: close the browser and other heavy apps, restart the SQL Server service (`Restart-Service 'MSSQL$SQLEXPRESS'` in an **admin** PowerShell), and run again.

The same problem made the first version of the seed script hang. An `ORDER BY` on the 50,000-row insert needed a memory grant it never got, so the script no longer sorts.

## Rules I'm taking away
1. **No queries inside loops.** Load related data in one query (projection, `Include`, or a grouped query).
2. **Index for the query you run:** filter columns first, then sort columns, in the sort direction.
3. **Measure p50 and p99 under load**, not one request in a browser. Problems like waiting for memory or connections only appear under concurrency.
4. **Read the SQL and the plan** before guessing: the SQL log shows *how many* queries run, and the plan shows *why* each one is slow.
