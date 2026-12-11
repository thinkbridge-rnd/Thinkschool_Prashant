# Day 5 · Piece 1 — Diagnose a slow endpoint using your traces

This piece proves the observability works: put a real performance bug in the code, find it with Jaeger, fix it, and confirm the fix in Jaeger.

- The bug is an **N+1 query**, the kind that slips into real code (the task preferred it to `Thread.Sleep`).
- The API is reorganised into an MVC folder structure, with controllers instead of minimal API endpoints.
- A test now fails if the N+1 comes back.
- Bonus: KQL queries that find slow endpoints, and the N+1 pattern itself, in App Insights.

A simpler warm-up experiment, a `Thread.Sleep(1500)` in `GET /api/quotes` found with Jaeger, is written up in [docs/thread-sleep-experiment.md](docs/thread-sleep-experiment.md).

The code starts from Day 4 Piece 5 (Serilog + OpenTelemetry → Jaeger), with its unit and integration tests.

## Folder structure

```
day-5/piece-1/
├── QuotesApi/
│   ├── Auth/           authentication + authorization: JWT, Entra ID, policies, handlers, token services
│   ├── Controllers/    AuthController, QuotesController, AuthorsController (+ ApiControllerBase)
│   ├── DTOs/           request/response records (was Contracts/)
│   ├── Data/           QuotesDbContext, DemoDataSeeder (was Infrastructure/)
│   ├── Extensions/     service registration: DataAccess, ApplicationServices, Swagger
│   ├── Middleware/     ExceptionMiddleware, TraceIdLoggingMiddleware
│   ├── Migrations/     EF Core migrations
│   ├── Models/         entities: Quote, User, RefreshToken, Result (was Domain/)
│   ├── Properties/     launchSettings.json
│   ├── Repositories/   data access: IQuoteRepository, IUserRepository + EF implementations
│   ├── Services/       business logic: QuoteService, AuthService (new)
│   ├── Telemetry/      OpenTelemetry setup + our ActivitySource
│   ├── Program.cs
│   ├── QuotesApi.csproj
│   ├── appsettings.json / appsettings.Development.json
│   └── .gitignore
├── tests/
│   ├── Quotes.Tests.Unit/
│   └── Quotes.Tests.Integration/
├── docs/
│   ├── slow-endpoints.kql          bonus KQL queries
│   └── thread-sleep-experiment.md  the Thread.Sleep experiment on GET /api/quotes
├── global.json
└── README.md
```

### What moved and why

| Change | Why |
|---|---|
| Minimal API endpoint lambdas → **controllers** (`[ApiController]`, attribute routes) | The MVC layout asked for. Each controller holds only HTTP concerns: input checks, status codes, `[Authorize]`/`[AllowAnonymous]`. |
| Logic from the endpoint lambdas → **Services/** (`QuoteService`, `AuthService`) | Controllers → services → repositories, one job per layer. This is where the N+1 lived, and where it is easy to see. |
| `Infrastructure/` split into **Data/**, **Repositories/** and **Telemetry/** | One folder per concern instead of a catch-all. |
| `Program.cs` registrations → **Extensions/** and `Auth/AuthorizationExtensions` | `Program.cs` reads as a list of what the app has. |
| Inline TraceId middleware → **Middleware/TraceIdLoggingMiddleware** | Every middleware in one place. |
| `ApiControllerBase.ValidationFailed(...)` | Builds 400s through MVC's `ProblemDetailsFactory`: the same problem+json shape (status, title, `errors`, traceId) as before. |

Routes, status codes, response bodies and authorization rules are unchanged. The existing tests prove it: **73 unit + 45 integration tests pass**.

The one visible difference is the trace tag `http.route`. A controller reports its route template `api/quotes`, where the minimal API group reported `/api/quotes/`. The two tracing tests that check this tag were updated.

## Step 1 — The slow endpoint: an N+1

New endpoint: **`GET /api/authors`**, anonymous. It returns every author with their number of quotes and their latest quote.

First version (commit "before"), in `Services/QuoteService.cs`:

```csharp
var authors = await quotes.GetAuthorNamesAsync(ct);               // 1 query

foreach (var author in authors)
{
    var count  = await quotes.CountByAuthorAsync(author, ct);       // +1 query per author
    var latest = await quotes.GetLatestTextByAuthorAsync(author, ct); // +1 query per author
    summaries.Add(new AuthorSummaryResponse(author, count, latest));
}
```

Each repository method is fine on its own. Called in a loop, they make **1 + 2 × N** queries.

To make it measurable, Development seeds **100 authors × 3 quotes** (`DemoData` in `appsettings.Development.json`, `Data/DemoDataSeeder.cs`). The demo data lives in a separate database, **`QuotesApiDay5`**, so it doesn't mix with the `QuotesApi` database the other pieces use. The custom span `get-author-summaries` groups the use case's work under one node in the trace.

## Step 2 — What Jaeger showed (before)

Five calls to `GET /api/authors`. The traces were read back from Jaeger (`/api/v3/traces`):

| Trace | Request | Spans | SQL spans | Slowest single SQL | `get-author-summaries` |
|---|---|---|---|---|---|
| 1323a368… | 371 ms | 203 | **201** | 4.4 ms | 350 ms |
| 8bb681fe… | 464 ms | 203 | **201** | 54.9 ms | 452 ms |
| 9f072c54… | 411 ms | 203 | **201** | 9.8 ms | 410 ms |
| 98be8148… | 348 ms | 203 | **201** | 36.2 ms | 347 ms |
| 34396a28… | 270 ms | 203 | **201** | 4.7 ms | 269 ms |

(The very first call took 3.8 s: start-up, JIT and the first SQL connection.)

The SQL statements in one trace:

```
100 ×  SELECT COUNT(*) FROM [Quotes] AS [q] WHERE [q].[IsDeleted] = CAST(? AS bit) AND [q].[Author] = @author
100 ×  SELECT TOP(?) [q].[Text] FROM [Quotes] AS [q] WHERE ... AND [q].[Author] = @author ORDER BY [q].[Id] DESC
  1 ×  SELECT DISTINCT [q].[Author] FROM [Quotes] ...
```

In the Jaeger UI this looks like a **staircase**: under `get-author-summaries`, a long column of tiny identical `mssql` spans, each starting when the previous one ends.

### The note (99 words)

> This trace showed the slow span was `get-author-summaries`, 350 of the 370 ms of `GET /api/authors`, because of an N+1 query: under it ran 201 sequential SQL spans: one `SELECT DISTINCT Author`, then a `COUNT(*)` and a `SELECT TOP(1) Text` for each of the 100 authors. No query was slow; most took under 5 ms. The cost was 201 round trips, each paying network and EF Core overhead. I'd fix it by replacing the loop with one `GROUP BY` query returning every author's count and latest quote, plus a test failing if the request runs more than one query.

## Step 3 — The fix

`Repositories/QuoteRepository.cs`: one query, and SQL Server does the grouping.

```csharp
public async Task<IReadOnlyList<AuthorSummaryResponse>> GetAuthorSummariesAsync(CancellationToken ct) =>
    await _db.Quotes
        .AsNoTracking()
        .GroupBy(q => q.Author)
        .OrderBy(g => g.Key)   // sort the groups BEFORE projecting (see below)
        .Select(g => new AuthorSummaryResponse(
            g.Key,
            g.Count(),
            g.OrderByDescending(q => q.Id).Select(q => q.Text).First()))
        .ToListAsync(ct);
```

The SQL EF Core sends, taken from the trace:

```sql
SELECT [q].[Author], COUNT(*),
       (SELECT TOP(1) [q0].[Text] FROM [Quotes] AS [q0]
        WHERE [q0].[IsDeleted] = 0 AND [q].[Author] = [q0].[Author] ORDER BY [q0].[Id] DESC)
FROM [Quotes] AS [q]
WHERE [q].[IsDeleted] = 0
GROUP BY [q].[Author]
ORDER BY [q].[Author]
```

- `QuoteService` now makes one call: `var summaries = await quotes.GetAuthorSummariesAsync(ct);`
- The three per-author repository methods were **removed**, so nobody can loop over them again.
- **Found while fixing:** the first version sorted *after* the projection (`.OrderBy(a => a.Author)`), and every call returned **500**. EF Core can't translate a sort on a record built through its constructor. Sorting the groups by key before `Select` fixes it, and the new test covers it.

## Step 4 — What Jaeger showed (after)

Same 100 authors, same five calls:

| Trace | Request | Spans | SQL spans | `get-author-summaries` |
|---|---|---|---|---|
| a4ccaa85… | 23 ms | 3 | **1** | 9 ms |
| 6952f59d… | 22 ms | 3 | **1** | 20 ms |
| 7eb70af7… | 19 ms | 3 | **1** | 17 ms |
| 290d16cc… | 16 ms | 3 | **1** | 15 ms |

(First calls after start-up: 654 ms and 164 ms, warm-up as before.)

| | Before | After |
|---|---|---|
| SQL queries per request | **201** | **1** |
| Spans per trace | 203 | 3 |
| Warm request time | 270–460 ms | **16–23 ms** (~20× faster) |
| Response | 100 authors | identical 100 authors |

The staircase is gone. `get-author-summaries` now has a single `mssql` child.

The N+1 also scaled with the data: 1,000 authors would mean 2,001 queries. The fixed version always runs one query.

## The regression test

`tests/Quotes.Tests.Integration/AuthorsEndpointTests.cs`:

| Test | Proves |
|---|---|
| `GetAuthors_ReturnsEachAuthorWithCountAndLatestQuote` | 10 authors, sorted, each with count 2 and its **latest** quote. |
| `GetAuthors_RunsOneSqlQuery_WhateverTheNumberOfAuthors` | Reads the request's own trace from the in-memory span exporter and counts EF Core spans: it must be **1**. |

Checked both ways. Against the N+1 code the second test fails with:

```
Expected sqlQueries to be 1 because the summaries must come from one grouped query,
not one query per author, but found 21 (difference of 20).
```

Against the fix, both tests pass. The test turns "look at Jaeger" into a check that runs on every push.

**Totals:** 73 unit tests and 47 integration tests, all passing.

## Bonus — KQL for App Insights

`docs/slow-endpoints.kql` holds four queries. Queries 1–3 were run against the real **QuoteApi** App Insights resource to confirm they parse and return data.

1. **Slow endpoints:** p95 and average duration per route over 24 hours, filtered to p95 > 300 ms.
2. **N+1 detector:** joins `requests` to their SQL `dependencies` on `operation_Id` and counts SQL calls per request per endpoint. This is the signature Jaeger showed: not slow SQL, but *many* SQL calls.

   ```kusto
   let window = ago(24h);
   requests
   | where timestamp > window
   | project operation_Id, endpoint = name, request_ms = duration
   | join kind=leftouter (
       dependencies
       | where timestamp > window and type == "SQL"
       | summarize sql_calls = count(), sql_ms = sum(duration) by operation_Id
     ) on operation_Id
   | extend sql_calls = coalesce(sql_calls, 0)
   | summarize requests = count(), avg_sql_calls = round(avg(sql_calls), 1),
               max_sql_calls = max(sql_calls), avg_request_ms = round(avg(request_ms), 1)
       by endpoint
   | where avg_sql_calls > 10
   | order by avg_sql_calls desc
   ```

   Before the fix, `GET api/authors` would show `avg_sql_calls ≈ 201`; after, 1.
3. **"Slow in our own code" detector:** request time minus dependency time, per endpoint. It finds the `Thread.Sleep` pattern ([docs/thread-sleep-experiment.md](docs/thread-sleep-experiment.md)): a slow request whose SQL is fast. Run against the real data, it puts `POST /api/auth/login` on top (~60 % of the time in its own code). That is BCrypt hashing, which is slow on purpose.
4. **Drill-down:** every SQL call of one request, in order, with its SQL text.

This piece's app exports to Jaeger only; App Insights export was added in Day 4 Piece 6. The queries work on any app that sends to App Insights.

## Run it yourself

```powershell
# 1. Jaeger (Docker Desktop running)
docker run -d --name jaeger-day5 -p 16686:16686 -p 4317:4317 -p 4318:4318 jaegertracing/jaeger:latest

# 2. The API (Development: creates QuotesApiDay5 and seeds 300 demo quotes on first start)
cd day-5/piece-1/QuotesApi
dotnet run --launch-profile http

# 3. Hit the endpoint a few times (or GET http://localhost:5235/api/authors in Postman, no auth)
1..5 | ForEach-Object { (Measure-Command { Invoke-RestMethod http://localhost:5235/api/authors }).TotalMilliseconds }
```

4. Open **http://localhost:16686**, choose Service **QuotesApi** and Operation **GET api/authors**, then click **Find Traces**. Open one trace and expand `get-author-summaries`.
5. To see the "before" trace, check out the "before" commit (`git checkout ba02d40 -- day-5/piece-1/QuotesApi`, then `git checkout HEAD -- day-5/piece-1/QuotesApi` to return), restart the API and repeat. You'll see the 201-span staircase.

**Tests** (Docker Desktop running):

```powershell
cd day-5/piece-1
dotnet test tests/Quotes.Tests.Unit/Quotes.Tests.Unit.csproj
dotnet test tests/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj
```
