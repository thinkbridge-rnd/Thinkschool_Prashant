# Day 4 · Piece 5 — OpenTelemetry tracing

Piece 4 gave every log line a `TraceId`. This piece adds **traces** for the same requests.

- A trace is a timeline of one request: one span for the request, with a child span for each piece of work inside it.
- Each EF Core query and each outbound HTTP call appears as a child span, with its duration.
- The spans are exported over OTLP, so Jaeger or the Aspire dashboard can show them.
- The `TraceId` on a log line is the same as the trace's ID, so you can jump from a log line to its trace.

The code starts from Day 4 Piece 4 (same API, same Serilog setup, same tests). Only tracing was added.

## What changed

| File | Change |
|---|---|
| `QuotesApi/QuotesApi.csproj` | Added `OpenTelemetry.Extensions.Hosting`, `.Instrumentation.AspNetCore`, `.Instrumentation.EntityFrameworkCore` and `.Instrumentation.Http`, plus `OpenTelemetry.Exporter.OpenTelemetryProtocol`, which provides `AddOtlpExporter`. All are 1.21.0, except the EF Core instrumentation (1.21.0-beta.2), which is only published as beta. |
| `QuotesApi/Infrastructure/Tracing.cs` (new) | The tracing setup: `AddOpenTelemetry().WithTracing(...)` with the three instrumentations, our own `ActivitySource`, and the OTLP exporter. The service name is `QuotesApi`. |
| `QuotesApi/Program.cs` | Calls `builder.Services.AddTracing()`. The log `TraceId` now comes from `Activity.Current`, the OpenTelemetry trace ID. Each host now owns its own Serilog logger; see "Two fixes" below. |
| `QuotesApi/Extensions/AuthEndpointExtensions.cs` | Custom span `verify-password` around the BCrypt check at login, with tags `user.id` and `auth.password_valid`. |
| `QuotesApi/Auth/RefreshTokenService.cs` | Custom span `rotate-refresh-token` around refresh-token rotation, with tags `user.id` and `refresh_token.outcome` (`rotated`, `reused`, `revoked`, `expired` or `unknown`). |
| `tests/.../InMemorySpanExporter.cs` (new), `QuotesApiFactory.cs` | Tests capture every span the app finishes, next to the real OTLP exporter. |
| `tests/.../TracingTests.cs` (new) | 4 new tests. |

**Removed from the copy:** `bin/` and `obj/` (build output). `global.json` was added back to pin the .NET 10 SDK.

## The setup

```csharp
// Infrastructure/Tracing.cs
public static readonly ActivitySource Source = new("QuotesApi");

services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("QuotesApi"))
    .WithTracing(tracing => tracing
        .AddSource("QuotesApi")                    // our own spans
        .AddAspNetCoreInstrumentation()            // one span per incoming request
        .AddEntityFrameworkCoreInstrumentation()   // one child span per SQL command
        .AddHttpClientInstrumentation()            // one child span per outbound HTTP call
        .AddOtlpExporter());                       // send to Jaeger / Aspire (default http://localhost:4317)
```

- `AddSource("QuotesApi")` matters. Without it, our own spans are created but dropped.
- The exporter's address comes from the standard `OTEL_EXPORTER_OTLP_ENDPOINT` variable. Nothing is hard-coded.

### Custom spans: work no library sees

Automatic instrumentation only sees ASP.NET Core, EF Core and HttpClient. Two operations in this API take real time and are invisible without our own spans.

```csharp
// Login: BCrypt is deliberately slow, often most of a login's time
using (var activity = Tracing.Source.StartActivity("verify-password"))
{
    activity?.SetTag("user.id", user?.Id);
    passwordValid = BCrypt.Net.BCrypt.Verify(...);
    activity?.SetTag("auth.password_valid", user is not null && passwordValid);
}

// Refresh: the rotation runs 3 queries in a transaction; they nest under this span
using var activity = Tracing.Source.StartActivity("rotate-refresh-token");
...
activity?.SetTag("refresh_token.outcome", result.Outcome); // rotated / reused / revoked / expired / unknown
```

The `refresh_token.outcome` tag is useful for support. The API answers every failed refresh with the same 401 on purpose, so the response doesn't reveal whether a token exists. The trace still shows why, for example `reused`, which means a stolen token was replayed.

The `?.` is required. `StartActivity` returns `null` when nobody is listening, for example when tracing is off, so the tags cost nothing then.

### Screenshot: `POST /api/quotes` in Jaeger

![Jaeger trace of POST /api/quotes: the request span with two nested EF Core (mssql) spans](docs/jaeger-trace-create-quote.png)

What the screenshot shows:

- One trace, `QuotesApi: POST /api/quotes/`, 336 ms in total.
- **Depth 2, 3 spans.** The request span (`201 POST`) has two EF Core child spans (`QuotesApi → localhost`, `mssql`).
- The first child is the session check (`SELECT … FROM [RefreshTokens]`). The second is the `INSERT INTO [Quotes]`, 35.2 ms.
- The trace ID in the URL is the same `TraceId` that appears on this request's console log lines.

### What a trace looks like (real output from Jaeger)

```
POST /api/auth/login             3534 ms
  QuotesApi (SELECT user)          70 ms     ← EF Core span (SQL text in db.statement)
  verify-password                 349 ms     user.id=1 auth.password_valid=true   ← custom span
  QuotesApi (INSERT refresh token) 62 ms

POST /api/auth/refresh            209 ms
  rotate-refresh-token            190 ms     refresh_token.outcome=rotated user.id=1
    QuotesApi (SELECT token+user)  22 ms
    QuotesApi (UPDATE old token)   20 ms
    QuotesApi (INSERT new token)    7 ms

POST /api/quotes/                 352 ms
  QuotesApi (session check)        58 ms
  QuotesApi (INSERT quote)         10 ms
```

- EF Core spans are named after the database (`QuotesApi`).
- The SQL is in the `db.statement` tag, with values replaced by `?`.

**Outbound HTTP:** the only outbound call this API makes is the download of Entra ID's signing keys (OpenID metadata). It runs when the first Entra token arrives, and shows as an HTTP child span of that request. Local JWT requests make no outbound calls.

## Logs ↔ traces: the same TraceId

```csharp
var traceId = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;
using (LogContext.PushProperty("TraceId", traceId))
```

Piece 4 used `context.TraceIdentifier`. That is ASP.NET Core's own request ID (for example `0HNQMJ5TJE5Q2`), not the trace ID: the tests showed this. Now the log line and the trace carry the same 32-character ID:

```
[14:14:36 INF] 0c8de783155d568f767d1d0698899be3 QuotesApi.Endpoints.Quotes: Created quote 4 for user local:1
```

Searching `0c8de783155d568f767d1d0698899be3` in Jaeger opens that request's trace.

If a caller sends a W3C `traceparent` header, the request joins the caller's trace. A front end or another service then shows up in the same timeline.

## Two fixes found while testing

1. **Wrong ID in the logs.** `context.TraceIdentifier` is not the OpenTelemetry trace ID, as explained above. It is now read from `Activity.Current`.
2. **Logs could go missing between test hosts.**
   - `AddSerilog(...)` sets the process-wide `Log.Logger` by default. When a host shuts down, it resets that logger to silent.
   - With many API hosts in one test run, one host's shutdown could silence the next host's logs. This made logging tests fail at random.
   - Now each host owns its logger (`preserveStaticLogger: true`), and `UseSerilogRequestLogging` is given that logger explicitly.
   - A single running API behaves exactly the same.

## Tests

| Test | Proves |
|---|---|
| `CreateQuote_IsOneTrace_WithEachEfQueryNestedUnderTheRequestSpan` | One trace per request, with the request span (`/api/quotes/`, 201) and at least 2 EF Core query spans as its children. |
| `LogLinesOfARequest_CarryTheTraceIdOfItsTrace` | The `TraceId` on the "Created quote" log line is a 32-hex W3C trace ID, and it finds that request's trace. |
| `Login_PasswordCheck_IsACustomSpanUnderTheRequest_TaggedWithTheUserId` | `verify-password` is a child of the login span and carries the right `user.id`. |
| `Refresh_RotationIsACustomSpan_WithItsQueriesInside_AndTheOutcomeTagged` | `rotate-refresh-token` sits under the request span, the EF queries sit under it, and the outcome is `rotated` and then `reused`. |

The tests send a `traceparent` header with a random trace ID, so each test knows its trace up front.

I checked that these tests catch real breakage. Removing `AddSource(...)` failed the two custom-span tests. Switching back to `context.TraceIdentifier` failed the logs-to-traces test.

**Totals:** 73 unit tests and 45 integration tests, all passing.

## How to test

**A. Automated tests.** Needs the .NET 10 SDK and Docker Desktop running.

```bash
cd day-4/piece-5
dotnet test tests/Quotes.Tests.Unit/Quotes.Tests.Unit.csproj
dotnet test tests/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj
```

To run only the tracing tests: `dotnet test tests/Quotes.Tests.Integration --filter "FullyQualifiedName~TracingTests"`.

**B. See the traces in Jaeger.**

1. Start Jaeger. It receives OTLP on port 4317, and its UI is on 16686:
   ```bash
   docker run --rm -d --name jaeger -p 16686:16686 -p 4317:4317 -p 4318:4318 jaegertracing/jaeger:latest
   ```
   You can use the Aspire dashboard instead:
   ```bash
   docker run --rm -d --name aspire -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard:latest
   ```
   Its UI is on http://localhost:18888; the login token is in `docker logs aspire`.
2. `cd day-4/piece-5/QuotesApi`, then `dotnet run --launch-profile http`. The API listens on `http://localhost:5235`.
3. Send three requests:
   1. `POST /api/auth/login` with the seed user. Copy the `access_token` and `refresh_token`.
   2. `POST /api/quotes` with the header `Authorization: Bearer <access_token>` and body `{"author":"Seneca","text":"Begin at once to live."}`.
   3. `POST /api/auth/refresh` with body `{"refresh_token":"<refresh_token>"}`.
4. Open http://localhost:16686, choose service **QuotesApi**, and click **Find Traces**. Check that:
   - each request is one trace;
   - the EF Core query spans are nested under the request span, and their SQL is in `db.statement`;
   - login has a `verify-password` span, and refresh has a `rotate-refresh-token` span with the queries inside it.
5. Copy the `TraceId` from a console log line, for example from `Created quote … for user local:1`. Paste it into Jaeger's search box: it opens that same request's trace.
6. Send the same `refresh_token` again. The response is 401, and the new trace's `rotate-refresh-token` span shows `refresh_token.outcome = reused`.
7. When done: `docker rm -f jaeger`.

## CI

Workflow [`.github/workflows/day-4-5.yml`](../../.github/workflows/day-4-5.yml), job `Build and test (OpenTelemetry)`.

- **Runs on:** pushes and PRs that touch `day-4/piece-5/`.
- **Steps:** builds, runs the unit and integration tests (SQL Server in Docker), and uploads the `.trx` results as the artifact `day-4-5-test-results`.
- **No collector needed:** the tests read spans from memory. The OTLP exporter's failed sends to `localhost:4317` do not affect the app or the tests.
