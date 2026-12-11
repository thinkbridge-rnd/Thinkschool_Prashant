# Day 5 — Diagnose a Slow Endpoint Using Traces (`Thread.Sleep` experiment)

## Objective

Check that OpenTelemetry and Jaeger can find a performance problem in an API endpoint, and show which part of the request is slow.

This is the simple version of the exercise. The main write-up ([../README.md](../README.md)) covers the realistic version, an N+1 query on `GET /api/authors`.

## What we did

### 1. Chose the endpoint

`GET /api/quotes`, the paged list of quotes. It is public, so it can be called from Postman or the browser with no token.

### 2. Added an intentional delay

In `QuotesApi/Controllers/QuotesController.cs`, at the start of `GetPage()`:

```csharp
[HttpGet(Name = "GetQuotes")]
[AllowAnonymous]
public async Task<IActionResult> GetPage(
    [FromQuery] int? page, [FromQuery] int? size, CancellationToken cancellationToken)
{
    // DAY 5: Intentional delay for performance diagnosis.
    Thread.Sleep(1500);   // blocks the request thread for 1.5 seconds

    var currentPage = page ?? 1;
    ...
}
```

`Thread.Sleep(1500)` pauses the thread that handles the request for 1,500 ms. It does no work and calls no database, so the time shows up only on the HTTP request span.

### 3. Measured three times

The steps were the same each time:
1. Start the API: `dotnet run --launch-profile http` in `day-5/piece-1/QuotesApi`. Jaeger runs in Docker on http://localhost:16686.
2. Call `GET http://localhost:5235/api/quotes`.
3. In Jaeger, choose Service **QuotesApi** and Operation **GET api/quotes**, then click **Find Traces** and open the newest trace.

| Stage | What was in the code | Response time |
|---|---|---:|
| Before introducing the delay | normal code | 111.96 ms |
| After introducing the delay | `Thread.Sleep(1500);` | **1593.42 ms** |
| After removing the delay | line commented out, API restarted | 65.92 ms |

The delay added about **1,481 ms** (1593.42 − 111.96), which matches the 1,500 ms sleep.

The "after" time is lower than the "before" time because of warm-up. The first requests after start-up pay for JIT compilation and opening the first SQL connection; later requests don't.

## How Jaeger showed the problem

A trace for `GET /api/quotes` has two levels:

```
GET api/quotes                    ← HTTP server span (the whole request)
 ├── SQL: SELECT COUNT(*) ...     ← database spans (EF Core / SqlClient)
 └── SQL: SELECT ... OFFSET ...
```

To find the slow part, compare the parent span with the sum of its children:

- **HTTP server span:** 1593.42 ms.
- **Database span(s):** about 34.91 ms.
- **The rest:** about 1,558 ms, spent in the request span itself and not in any child.

When a parent span is long but its children are short, the time is spent **in our own code** between the child spans. No database, external call or other service is involved.

### Screenshot

![Jaeger trace graph for GET api/quotes with the delay](../QuotesApi/Image/image.png)

This is the Jaeger **Trace Graph** view of another slow run (trace `cb1990c`):

| Node | Spans | Time | Share of the request |
|---|---|---:|---:|
| `QuotesApi` — `GET api/quotes` (HTTP server span) | 1 | 1711.83 ms | 100 % |
| `QuotesApi` — `QuotesApiDay5` (SQL spans to the database) | 3 | 53.45 ms | **3.12 %** |

About 97 % of the request is outside the database: that is the sleep.

## Root cause

The slow HTTP server span was caused by the blocking call `Thread.Sleep(1500)` inside `GetPage()`.

The database spans took only about 35 ms (about 2 % of the request), so the database was **not** responsible for the delay.

### Why `Thread.Sleep` is especially bad in ASP.NET Core

- It **blocks** a thread-pool thread for the whole 1.5 s. That thread can't serve any other request in the meantime.
- Under load, many blocked threads lead to **thread-pool starvation**: every endpoint gets slow, not only this one.
- `await Task.Delay(1500)` would make the request just as slow, but it releases the thread while waiting. In real code, the fix is to remove the wait, not to swap it for `Task.Delay`.

## Resolution

1. Removed the delay. In the code it is now commented out: `//Thread.Sleep(1500);`.
2. Restarted the API.
3. Called the endpoint again and opened the new trace in Jaeger. The request took **65.92 ms**.

![Jaeger trace graph for GET api/quotes after removing the delay](../QuotesApi/Image/image2.png)

| Node | Spans | Time | Share of the request |
|---|---|---:|---:|
| `QuotesApi` — `GET api/quotes` (HTTP server span) | 1 | 65.92 ms | 100 % |
| `QuotesApi` — `QuotesApiDay5` (SQL spans to the database) | 2 | 22.00 ms | **33.37 %** |

| | With the delay | After the fix |
|---|---:|---:|
| Request | 1711.83 ms | **65.92 ms** |
| Database | 53.45 ms | 22.00 ms |
| Database share of the request | 3.12 % | 33.37 % |

The database now accounts for about a third of the request, not 3 %. The 1.5 s of waiting outside the database is gone.

## Bonus — find similar endpoints in App Insights

Query 3 in [slow-endpoints.kql](slow-endpoints.kql) looks for this same signature across every endpoint: requests that are slow while their dependencies are fast. For each endpoint it computes `own_code_ms = request time − dependency time` and keeps the endpoints that average over 300 ms with more than half of that time in their own code.

## Conclusion

- OpenTelemetry collected both the request span and the database spans.
- Comparing the parent span with its children in Jaeger showed **where** the time went: our code, not the database.
- After the blocking call was removed, the endpoint returned to normal speed (about 66 ms), and Jaeger confirmed it.

### `Thread.Sleep` vs the N+1 (the main exercise)

| | `Thread.Sleep` on `GET /api/quotes` | N+1 on `GET /api/authors` |
|---|---|---|
| What the trace looks like | one long span with **few, short** children | **201 short** SQL children, one after another |
| Where the time goes | inside our own code (idle waiting) | many database round trips |
| Clue in Jaeger | parent time ≫ sum of children | number of child spans |
| Fix | remove the blocking call | replace the loop with one `GROUP BY` query |

**Result:** Day 5 observability and performance diagnosis completed successfully.
