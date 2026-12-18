# Day 11 Piece 1: Profile a slow endpoint

> Performance day. Add a deliberately slow endpoint to your Week-1 API (e.g. an N+1 over authors→quotes plus a missing index). Profile it: capture p50/p99 under load (use `bombardier` or `k6`), the SQL it emits, and the execution plan.

**Starting point:** a copy of the Day 7 Piece 3 `QuotesApi`, the latest version of the Week-1 API. It already has `Authors → Quotes` (`Quote.AuthorId`) and runs on SQL Server.

---

## The idea in 30 seconds

`GET /api/authors/latest-quotes/slow` returns every author with their 3 newest quotes. It is slow for **two reasons**:

| Problem | Where it lives | What it costs |
|---|---|---|
| **N+1 queries** | C# code: a query **inside a loop** | 1 query for the authors + 1 query **per author** = **101 SQL statements** for one request |
| **Missing index** | Database: no index on `Quotes(AuthorId, CreatedAt)` | Each of those statements **reads the whole Quotes table** (50,000 rows) and sorts it, to return 3 rows |

We profile it in the three ways the task asks:

| Tool | Question it answers | Result |
|---|---|---|
| **k6** (load test) | How slow is it for users under load? | **p50 19.2 s, p99 19.8 s** |
| **SQL log** (EF Core) | What SQL does it send, and how much? | **101 statements** per request |
| **Execution plan** (SQL Server) | Why is each statement slow? | **Clustered Index Scan** of 50,000 rows **+ Sort**, plus SQL Server's own **Missing Index** hint |

Then we **fix it**: `GET /api/authors/latest-quotes/fixed` returns the same JSON with **1 query + the index back**. p50 drops from **19.2 s to 14.8 ms** (see [Before / after](#before--after)).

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
- With 100 authors that's **1 + 100 = 101 SQL statements** for **one** HTTP request.
- Each statement has a fixed cost (network round trip, SQL Server work, EF Core overhead). 101 of them add up.
- It grows with the data: 1,000 authors means 1,001 queries.
- It's easy to miss because the code reads naturally and gives the right answer. You only see it in the SQL log or a trace.

### 2. Missing index
A table without a suitable index is like a book without an index page: to find one author's quotes, SQL Server reads every page.

- **Without** `IX_Quotes_AuthorId_CreatedAt`: a **Clustered Index Scan** reads all 50,000 rows to find one author's 500, then a **Sort** orders them by `CreatedAt` to pick the newest 3. The sort also needs a **memory grant** (RAM for sorting).
- **With** the index `(AuthorId, CreatedAt DESC)`: SQL Server could **seek** straight to the author and read the 3 newest rows, which are already in order. No scan, no sort.

N+1 and the missing index **multiply**: the expensive scan-and-sort runs **100 times per request**.

### 3. p50 and p99 (percentiles)
Sort all request times from fastest to slowest:
- **p50 (median):** half the requests were faster. It's the **typical** experience.
- **p99:** 99% were faster, 1% slower. It's the **worst experience most users still see**.

Averages hide problems; percentiles show both the typical user and the unlucky ones.

### 4. Load testing with k6
k6 simulates users. `10 VUs for 30s` means 10 virtual users, each sending a request, waiting for the answer and sending the next, for 30 seconds. It reports p50, p90, p99, requests per second and failures. The script is [load-tests/latest-quotes.js](load-tests/latest-quotes.js).

### 5. Reading the SQL the API sends
In Development, `appsettings.Development.json` sets `Microsoft.EntityFrameworkCore.Database.Command` to `Debug`, so every SQL statement EF Core runs is printed in the API console as `Executed DbCommand (Xms)`. The **trace ID** at the start of each log line groups all statements of one HTTP request, which is how we counted 101.

### 6. Execution plans
An execution plan is SQL Server's step-by-step recipe for a query. Things to look for:
- **Scan** (reads everything) vs **Seek** (jumps to the rows)
- **Sort**: expensive, and needs memory
- **Logical reads** (`SET STATISTICS IO ON`): 8 KB pages read; lower is better
- The green **"Missing Index"** hint: SQL Server telling you which index it wanted

---

## What changed (and why)

| File | Change | Why |
|---|---|---|
| [QuotesApi/Extensions/AuthorEndpointExtensions.cs](QuotesApi/Extensions/AuthorEndpointExtensions.cs) | **New.** `GET /api/authors/latest-quotes/slow` (lines 28–57) | The deliberately slow endpoint (N+1) |
| [QuotesApi/Extensions/AuthorEndpointExtensions.cs](QuotesApi/Extensions/AuthorEndpointExtensions.cs) | **New.** `GET /api/authors/latest-quotes/fixed` (lines 59–96) | The fix: the same JSON from **one** `OUTER APPLY` query |
| [QuotesApi/Contracts/AuthorLatestQuotesResponse.cs](QuotesApi/Contracts/AuthorLatestQuotesResponse.cs) | **New.** `AuthorId`, `Author`, `LatestQuotes` | The endpoint's response shape |
| [QuotesApi/Program.cs](QuotesApi/Program.cs) (line 190) | Added `app.MapAuthorEndpoints();` | Registers the endpoint |
| [QuotesApi/appsettings.Development.json](QuotesApi/appsettings.Development.json) (line 3) | Database `QuotesDay7` → **`QuotesDay11`** | Day 11 gets its own database, so Day 7's data and indexes are not touched |
| [QuotesApi/Properties/launchSettings.json](QuotesApi/Properties/launchSettings.json) | `KeyVault__Uri: ""`, `launchBrowser: false` | **Safety.** The User Secrets this project shares with Day 4–7 contain a Key Vault URI, so a normal `dotnet run` would connect to Azure Key Vault and send telemetry to App Insights. The empty environment variable overrides the secret, and the app logs `Application Insights is off` |
| [sql/01-seed-perf-data.sql](sql/01-seed-perf-data.sql) | **New.** 100 authors × 500 quotes = 50,000 quotes | With little data everything is fast. A missing index only hurts on a big table, and N+1 only hurts with many authors |
| [sql/02-drop-index.sql](sql/02-drop-index.sql) | **New.** Drops `IX_Quotes_AuthorId_CreatedAt` | Creates the "missing index" problem |
| [sql/03-execution-plan.sql](sql/03-execution-plan.sql) | **New.** Runs the endpoint's exact per-author SQL with `STATISTICS IO/TIME/XML`, plus the missing-index DMVs | Captures the execution plan |
| [sql/04-add-index.sql](sql/04-add-index.sql) | **New.** Puts the index back | Fixes the missing index, so the database matches the EF model again |
| [sql/05-fixed-plan.sql](sql/05-fixed-plan.sql) | **New.** The fixed endpoint's SQL with `STATISTICS IO/TIME/XML` | Execution plan **after** the fix |
| [load-tests/latest-quotes.js](load-tests/latest-quotes.js) | **New.** k6 script; `ENDPOINT=slow\|fixed`; prints p50/p90/p99 and saves `results/<LABEL>.json` | The load test |
| [run-load-tests.ps1](run-load-tests.ps1) | **New.** `-Test slow`: drops the index and tests `/slow`. `-Test fixed`: adds it back and tests `/fixed` | One command per load test |
| [results/](results/) | **New.** k6 numbers (`slow-no-index.json`, `slow-with-index.json`, `fixed-with-index.json`) and `slow-no-index.sqlplan` (the actual plan; open it in SSMS) | Evidence |

No migration was added. The index is part of the EF model (Day 7); the scripts only switch it off and on in the database.

---

## Steps to run

**Prerequisites:** .NET 10 SDK, SQL Server Express (`localhost\SQLEXPRESS`), `sqlcmd`, and **k6**. Install k6 with `winget install k6 --source winget`, or download the zip from <https://github.com/grafana/k6/releases> and use the `k6.exe` inside. Close heavy apps first: see [Troubleshooting](#troubleshooting-memory).

All commands run from `D:\thinkSchool\day-11\piece-1` in PowerShell.

**1. Start the API** (window 1). The first start creates the `QuotesDay11` database through the migrations.
```powershell
cd QuotesApi
dotnet run --launch-profile http
```
Wait for `Now listening on: http://localhost:5235`, and check that it also prints `Application Insights is off`.

**2. Load the data and remove the index** (window 2)
```powershell
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\01-seed-perf-data.sql    # prints 100 / 50000
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\02-drop-index.sql        # only PK_Quotes is left
```

**3. Call the endpoint once and capture the SQL**
```powershell
curl.exe -s -o NUL -w "slow: %{http_code} %{time_total}s`n" http://localhost:5235/api/authors/latest-quotes/slow
```
Look at window 1: one `SELECT ... FROM [Authors]`, then 100 × `SELECT TOP(@p) ... WHERE ... [AuthorId] = @author_Id`.

**4. Capture the execution plan**
- **SSMS:** open `sql\03-execution-plan.sql`, connect to `QuotesDay11`, press **Ctrl+M** (Include Actual Execution Plan), then run it. Look at the *Execution plan* tab and the *Messages* tab (logical reads).
- **Command line:** `sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -y 0 -i sql\03-execution-plan.sql`
- Or just open the saved plan, [results/slow-no-index.sqlplan](results/slow-no-index.sqlplan), in SSMS.

**5. Load test: p50/p99** (about 1 minute)
```powershell
.\run-load-tests.ps1                         # if k6 is on PATH
.\run-load-tests.ps1 -K6 C:\tools\k6.exe     # or give the path to k6.exe
```
**bombardier alternative** (same idea; `-l` prints the latency percentiles):
```powershell
bombardier -c 10 -d 30s -l http://localhost:5235/api/authors/latest-quotes/slow
```

**6. The fix: index back + the one-query endpoint**
```powershell
curl.exe -s -o NUL -w "fixed: %{http_code} %{time_total}s`n" http://localhost:5235/api/authors/latest-quotes/fixed
.\run-load-tests.ps1 -Test fixed                         # adds the index back, then k6 on /fixed
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -I -l 60 -i sql\05-fixed-plan.sql   # plan after the fix
```
Window 1 now shows **one** `Executed DbCommand` for the request instead of 101. Keep the `-I` on sqlcmd: without it SQL Server can't use the filtered index and you'd see a scan the API never does.

Check that both endpoints return the same JSON:
```powershell
(curl.exe -s http://localhost:5235/api/authors/latest-quotes/slow) -eq (curl.exe -s http://localhost:5235/api/authors/latest-quotes/fixed)   # True
```

Stop the API with Ctrl+C when done. The index stays, so the database matches the EF model again.

---

## Results (my run)

### 1. p50 / p99 under load (k6)
`GET /api/authors/latest-quotes/slow`, index missing, **10 VUs for 30 s** ([results/slow-no-index.json](results/slow-no-index.json)):
```
=== 1-slow-no-index  (http://localhost:5235/api/authors/latest-quotes/slow, 10 VUs, 30s) ===
requests : 20  (0.5 req/s)   failed: 0.00%
p50      : 19246.3 ms
p90      : 19694.1 ms
p99      : 19804.6 ms
avg/max  : 19217.9 ms / 19829.5 ms
```

| Metric | Value |
|---|---:|
| **p50** | **19,246 ms** (19.2 s) |
| p90 | 19,694 ms |
| **p99** | **19,805 ms** (19.8 s) |
| avg / min / max | 19,218 / 18,585 / 19,830 ms |
| Requests in 30 s | 20 (**0.5 requests/second**) |
| Failed | 0% |

A single request without load (curl): **19.7 s**.

What the numbers say:
- **Every request takes about 19 seconds.** For a list of 100 authors, that is unusable.
- **p50 and p99 are almost the same** (19.2 s vs 19.8 s). The slowness isn't bad luck on a few requests: **every** request does the same 101 queries and the same 100 table scans.
- **0.5 requests/second** with 10 users: the server can serve only one request every 2 seconds. Each request holds a database connection and SQL Server's CPU for 19 s, so the users wait on each other.
- **0% failed:** the endpoint is slow but correct, which is exactly why this kind of problem reaches production.

### 2. The SQL it emits (from the API log)
**101 statements for one request:**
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
From the log: `Executed DbCommand (20ms)` … `(51ms)` for each per-author statement, then
`HTTP GET /api/authors/latest-quotes/slow responded 200 in 19731.5631 ms`.

`[q].[IsDeleted] = CAST(0 AS bit)` comes from the soft-delete query filter (`HasQueryFilter`) that Day 7 put on `Quote`.

### 3. The execution plan (per-author statement, index missing)
Captured with [sql/03-execution-plan.sql](sql/03-execution-plan.sql), actual plan: [results/slow-no-index.sqlplan](results/slow-no-index.sqlplan).
```
Top (3 rows)
 └─ Sort  (ORDER BY CreatedAt DESC)            memory grant 1,024 KB
     └─ Clustered Index Scan  PK_Quotes        rows read: 50,000  (the WHOLE table)
```
`SET STATISTICS IO / TIME`:
```
Table 'Quotes'. Scan count 1, logical reads 1473, physical reads 597, read-ahead reads 1469
SQL Server Execution Times: CPU time = 47 ms,  elapsed time = 167 ms
```
SQL Server's own **Missing Index** suggestion (in the plan and in `sys.dm_db_missing_index_details`):

| Table | Equality columns | Include columns | Estimated improvement |
|---|---|---|---:|
| `Quotes` | `IsDeleted, AuthorId` | `Text, CreatedAt` | **93.9%** |

What the plan says:
- **Clustered Index Scan:** to find **one** author's quotes, SQL Server reads **all 50,000 rows** (1,473 pages), because no index starts with `AuthorId`.
- **Sort:** it then sorts that author's rows by `CreatedAt` to find the newest 3. A sort needs a **memory grant** (1 MB here).
- **Top:** only then does it keep 3 rows. Nearly everything it read is thrown away.
- **This plan runs 100 times per request.** 100 × about 170–190 ms ≈ **17–19 s**, which is exactly the p50 k6 measured. The execution plan explains the load-test number.
- SQL Server estimates that the missing index would make this query **93.9% cheaper**.

### How it all fits together
```
1 HTTP request
 └─ 101 SQL statements (N+1)                         <- SQL log
     └─ 100 × (scan 50,000 rows + sort)              <- execution plan
         └─ ≈ 19 s per request, 0.5 req/s            <- k6: p50 19.2 s, p99 19.8 s
```

---

## The fix

### Before / after
All at **10 VUs for 30 s**, same machine, same 50,000 quotes, same JSON returned:

| Endpoint | Index | SQL per request | Requests in 30 s | req/s | **p50** | p90 | **p99** |
|---|---|---:|---:|---:|---:|---:|---:|
| `/slow` | missing | 101 | 20 | 0.5 | **19,246 ms** | 19,694 ms | **19,805 ms** |
| `/slow` | back | 101 | 2,626 | 87 | **107 ms** | 136 ms | **230 ms** |
| `/fixed` | back | **1** | **19,457** | **648** | **14.8 ms** | 19.2 ms | **27.6 ms** |

Files: [slow-no-index.json](results/slow-no-index.json), [slow-with-index.json](results/slow-with-index.json), [fixed-with-index.json](results/fixed-with-index.json).

- **The index alone** (row 1 → 2): every per-author query becomes a seek. p50 goes from 19.2 s to 107 ms, **180× faster**. But there are still 101 round trips per request.
- **The index plus one query** (row 2 → 3): 101 round trips become 1. p50 goes from 107 ms to 14.8 ms, another **7×**. Throughput goes from 0.5 to 648 requests/second, **about 1,300×**.
- p50 and p99 are now both small (15 ms and 28 ms), so the typical user and the unlucky user both get a fast answer.

### The fixed query
```sql
SELECT a.Id AS AuthorId, a.Name AS Author, q.Text, q.CreatedAt
FROM Authors AS a
OUTER APPLY (
    SELECT TOP (3) q.Text, q.CreatedAt
    FROM Quotes AS q
    WHERE q.AuthorId = a.Id AND q.IsDeleted = 0
    ORDER BY q.CreatedAt DESC
) AS q
```
`OUTER APPLY` means "for each author, run this small query". The `OUTER` keeps authors with no quotes (they come back with an empty list, like `/slow`). The C# then groups the 300 rows into one entry per author.

Plan and reads ([sql/05-fixed-plan.sql](sql/05-fixed-plan.sql)):
```
Nested Loops (Left Outer Join)
 ├─ Index Scan     Authors                         100 authors
 └─ Top (3)
     └─ Nested Loops
         ├─ Index Seek     IX_Quotes_AuthorId_CreatedAt   jump to the author, newest first
         └─ Key Lookup     PK_Quotes                      fetch Text for those 3 rows only

Table 'Quotes'. Scan count 100, logical reads 1228
```
- **Index Seek + Top 3** instead of Clustered Index Scan + Sort: SQL Server reads 3 rows per author, already in order. No sort, so **no memory grant**, which matters on this low-memory laptop.
- **1,228 logical reads for ALL 100 authors**, compared with 1,473 for **one** author before (147,300 per request).

### Why raw SQL and not LINQ (what I tried first)
My first `/fixed` was a LINQ query (`from a in db.Authors from q in db.Quotes.Where(...).OrderByDescending(...).Take(3).DefaultIfEmpty() ...`). It was one query and returned the right JSON, but under load it was **slower than the N+1**:

| First try (LINQ, index back) | Requests in 30 s | p50 | p99 |
|---|---:|---:|---:|
| `/fixed` with LINQ | 58 | 5,654 ms | 9,005 ms |

The execution plan explained why. EF Core translates "top 3 per author" into `ROW_NUMBER() OVER (PARTITION BY AuthorId ORDER BY CreatedAt DESC)` over **all** quotes, then filters `row <= 3`. So SQL Server read the **whole index (50,000 rows)** and did **50,000 key lookups** to fetch `Text`, only to keep 300 rows. **One query is not automatically a fast query**; you still have to read its plan.

`OUTER APPLY` with `TOP (3)` gives SQL Server a query it can answer with a seek per author. EF Core runs it with `db.Database.SqlQuery<AuthorQuoteRow>($"...")`; the string is an interpolated `FormattableString`, so any value put in it would become a SQL parameter, not concatenated text. Raw SQL skips the global query filter, so `IsDeleted = 0` is written out.

---

## Troubleshooting: memory

These numbers come from a laptop with 7.6 GB of RAM and only about **0.7 GB free**. SQL Server Express was squeezed to about 57 MB, with a pool of about 5–7 MB for sort memory grants. That makes everything slower than on a healthy machine (more disk reads: `physical reads 597` above). It doesn't change the conclusions; the N+1 and the full scans are there either way.

How to check:
```sql
SELECT physical_memory_in_use_kb/1024 AS sql_mem_mb, process_physical_memory_low FROM sys.dm_os_process_memory;
SELECT target_memory_kb/1024 AS grant_pool_mb, waiter_count FROM sys.dm_exec_query_resource_semaphores;
```
If `process_physical_memory_low = 1` or the grant pool is only a few MB, queries that sort can wait for memory (wait type **`RESOURCE_SEMAPHORE`**) until they time out after 30 s, and the API returns **500**. To fix it:
1. Close the browser and other heavy apps. Rebooting the laptop is the surest way to clear memory pressure.
2. Optional: tell SQL Server to keep at least 1 GB once it has it, so Windows can't squeeze it back down to a few MB:
   ```powershell
   sqlcmd -S "localhost\SQLEXPRESS" -E -Q "EXEC sp_configure 'show advanced options', 1; RECONFIGURE; EXEC sp_configure 'min server memory (MB)', 1024; RECONFIGURE;"
   ```
   To undo it later, run the same command with `16` (the default) instead of `1024`.
3. Restart the SQL Server service in an **admin** PowerShell: `Restart-Service 'MSSQL$SQLEXPRESS'`, then run again.

The same problem made the first version of the seed script hang: an `ORDER BY` on the 50,000-row insert needed a memory grant it never got. The seed script no longer sorts.

## Rules I'm taking away
1. **No queries inside loops.** Load related data in one query.
2. **Index for the query you run:** filter columns first, then sort columns, in the sort direction.
3. **Measure p50 and p99 under load**, not one request in a browser.
4. **Read the SQL and the plan** before guessing: the SQL log shows *how many* queries run, and the plan shows *why* each one is slow.
5. **Re-measure the fix.** My first "fixed" query was one statement and still slower than the N+1. Only the load test and the plan showed it.
