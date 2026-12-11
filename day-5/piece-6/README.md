# Day 5 · Piece 6 — Polly resilience for outbound HTTP calls

**Rule from the task:** if the API calls another API, wrap that call in Polly: retries with jittered exponential backoff, a circuit breaker and a timeout. Log every retry, and never swallow a failure.

## Which outbound HTTP calls does QuotesApi make?

| Call | Over HTTP? | What this piece does |
|---|---|---|
| **Entra ID metadata + signing keys** (`{Authority}/.well-known/openid-configuration` → JWKS on `login.microsoftonline.com`), downloaded by the JWT bearer handler to validate Entra tokens | **Yes**, through `JwtBearerOptions.Backchannel` | **Wrapped in Polly** (named client `entra-id-metadata`) |
| Azure SQL | No, TDS protocol | Not HTTP. SqlClient has its own connection retry. |
| Application Insights export, Key Vault | Yes, but inside Azure SDKs | Azure SDKs already include retries (Azure.Core pipeline) |

So there is exactly **one** HTTP dependency of our own: Entra ID token validation. It is active only when `EntraId:TenantId` and `EntraId:ClientId` are configured, which is the case for the SPA scenario from Day 4. Without them, Entra tokens aren't accepted, the client is never created, and nothing changes.

## The pipeline

```csharp
services.AddHttpClient("entra-id-metadata")
        .AddHttpMessageHandler(...FinalOutcomeLoggingHandler...)   // outermost: logs the FINAL failure
        .AddResilienceHandler("default", b => b
            .AddTimeout(total 10 s)
            .AddRetry(3 retries, exponential, jitter)
            .AddCircuitBreaker(50 % failures over 30 s)
            .AddTimeout(3 s per attempt));
```

```
FinalOutcomeLoggingHandler     logs an Error if the call still failed after everything below
 └ total timeout      10 s     the whole call: every attempt + every backoff delay
    └ retry           3×       1 s, 2 s, 4 s (± jitter); retries 5xx, 408, 429, HttpRequestException,
                               attempt timeouts; honours Retry-After
       └ circuit breaker       opens at ≥ 50 % failed attempts within 30 s (min. 5 attempts),
                               stays open 15 s (calls fail instantly), then lets one trial call through
          └ attempt timeout 3 s  one hung attempt becomes a retry instead of eating the 10 s
             └ HttpClient (SocketsHttpHandler, connections recycled every 5 min)
```

### Why this order (and how it differs from the literal task text)

The task writes `b.AddRetry(...).AddCircuitBreaker(...).AddTimeout(...)` but also asks for a **total** timeout of 10 s. In Polly the first strategy added is the **outermost**, so a timeout added last applies to each single attempt, not to the total. The pipeline therefore has two timeouts. This is the same layout as Microsoft's `AddStandardResilienceHandler`:

| Position | Strategy | Effect |
|---|---|---|
| Outer | **total timeout 10 s** | The caller never waits more than 10 s, however many retries are left |
| | retry | Retries see the failures from everything inside them |
| | circuit breaker | Inside the retry, so it counts **every attempt**. When it is open, the retry doesn't retry `BrokenCircuitException`, so the call fails immediately. |
| Inner | **attempt timeout 3 s** | A hung connection becomes a fast retry |

### Defaults (configurable: `HttpResilience` in appsettings.json, or env vars like `HttpResilience__TotalTimeout`)

| Setting | Value | Why |
|---|---|---|
| `MaxRetryAttempts` | 3 | Task default |
| `RetryBaseDelay` | 1 s | Exponential with jitter: ~1 s, ~2 s, ~4 s. Jitter keeps all instances from retrying in lockstep, which would hammer a recovering service. |
| `FailureRatio` / `SamplingDuration` | 0.5 / 30 s | Task default |
| `MinimumThroughput` | 5 | Polly's default is 100 calls per window. The metadata endpoint is called a few times per hour, so with 100 the circuit could **never** open. |
| `BreakDuration` | 15 s | How long calls fail fast before one trial call |
| `TotalTimeout` / `AttemptTimeout` | 10 s / 3 s | Task default for total; 3 s leaves room for a few attempts within 10 s |

Bad combinations (e.g. attempt timeout > total, sampling window < 2 × attempt timeout) **stop the app at startup** (`HttpResilienceOptionsValidator`, `ValidateOnStart`).

## Logging: every retry, no silent failure

| Event | Level | Example (real output from the local test) |
|---|---|---|
| Attempt timed out | Warning | `HTTP entra-id-metadata: attempt timed out after 00:00:03` |
| Retry | Warning | `HTTP entra-id-metadata: retry 1 of 3 in 921 ms after TimeoutRejectedException: …` |
| Total timeout | Error | `HTTP entra-id-metadata: gave up after the total timeout of 00:00:10` |
| Circuit opened / half-open / closed | Error / Warning / Information | `HTTP entra-id-metadata: circuit OPENED for 00:00:15 after TimeoutRejectedException …; calls fail fast until then` |
| **Final failure** | Error (with exception) | `HTTP entra-id-metadata: GET https://…/.well-known/openid-configuration failed after 10060 ms (retries included): …` |

**Why `FinalOutcomeLoggingHandler` exists.** When the signing keys can't be downloaded, the JWT bearer handler answers a plain **401**. It logs `IDX10500: … No security keys were provided` only at *Information*, which this app's log filter hides. Without this handler, an Entra outage would look like "all users suddenly send bad tokens". It never catches anything: the exception is rethrown, and the response is returned unchanged. The URL is logged without its query string.

**Why `"Polly": "Fatal"` in the Serilog overrides.** Polly also logs every event itself, with a stack trace per attempt, so each event would appear twice. The `QuotesApi.HttpResilience` messages above cover every event, name the client and state the outcome. Polly's **metrics** (the `Polly` meter) are unaffected.

## Verified locally (no Azure involved)

The API ran in Production mode against Piece 2's local SQL container. Entra ID was "enabled" with a fake tenant, and a request carried an unsigned token that claims to come from that tenant. That forces the metadata download.

**A. Entra unreachable** (`EntraId:Instance=https://localhost:5298/`, nothing listening):

| Call | Result | What happened |
|---|---|---|
| 1 | 401 after **10.4 s** | Attempt 3 s timeout → retry 921 ms → timeout → retry 1208 ms → … → **total timeout 10 s** → final Error logged |
| 2 | 401 after 4.0 s | More failed attempts → **circuit OPENED** (≥ 5 attempts, 100 % failed) |
| 3, 4 | 401 after **0.0 s** | Circuit open: `BrokenCircuitException`, no network call, logged as an Error |

**B. Real `login.microsoftonline.com`, unknown tenant**: Entra answers **400**. That is not transient, so there were **no retries** (correct), and the result was logged as `failed with 400`.

Not tested locally: the half-open → closed recovery, which needs a fake endpoint that comes back. This is Polly's built-in behaviour, and it is logged when it happens.

## Run it

```powershell
cd D:\thinkSchool\day-5\piece-6
dotnet build QuotesApi
```

### Automated tests: forced transient failures (`tests/QuotesApi.Tests/Resilience`)

The tests use the app's real `AddResilientHttpClient` and replace only the network, with a scripted handler. Delays are shortened (100 ms base delay, 0.5 s per-attempt timeout) so the suite runs in seconds.

```powershell
dotnet test tests/QuotesApi.Tests --logger "console;verbosity=detailed"
```

| Test | Forced failure | Asserted |
|---|---|---|
| `Transient_503s_are_retried_with_backoff_and_the_call_then_succeeds` | 503, 503, then 200 | 200 returned, 3 network calls, 2 `retry N of 3` warnings, no error |
| `When_every_retry_fails_the_last_error_reaches_the_caller_and_is_logged` | 503 forever | 503 returned (not swallowed), 4 calls, 3 retry warnings, 1 final Error |
| `A_hung_attempt_times_out_and_is_retried` | Attempt 1 never answers | Attempt timeout logged, retried, 200 |
| `A_non_transient_400_is_not_retried` | 400 | 1 call, no retries, Error logged |
| `Repeated_failures_open_the_circuit_and_later_calls_fail_fast_without_touching_the_network` | 503 forever | `circuit OPENED`, then `BrokenCircuitException` with **no** network call |

Reproduce test A yourself, with SQL Server from Piece 2 (`docker compose up -d` in `day-5/piece-2`):

```powershell
$env:ConnectionStrings__Quotes = "Server=localhost,14333;Database=QuotesApiPollyTest;User Id=sa;Password=<sa password from day-5/piece-2/.env>;TrustServerCertificate=True"
$env:Jwt__SigningKey = "<JWT_SIGNING_KEY from day-5/piece-2/.env>"
$env:ASPNETCORE_ENVIRONMENT = "Production"; $env:ASPNETCORE_URLS = "http://localhost:5199"
$env:EntraId__Instance = "https://localhost:5298/"        # nothing listens here
$env:EntraId__TenantId = "11111111-1111-1111-1111-111111111111"
$env:EntraId__ClientId = "22222222-2222-2222-2222-222222222222"
dotnet run --project QuotesApi --no-launch-profile
```

In a second terminal:

```powershell
function B64([string]$s) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($s)).TrimEnd('=').Replace('+','-').Replace('/','_') }
$exp = [DateTimeOffset]::UtcNow.AddHours(1).ToUnixTimeSeconds()
$jwt = (B64 '{"alg":"RS256","typ":"JWT"}') + '.' + (B64 "{`"iss`":`"https://localhost:5298/11111111-1111-1111-1111-111111111111/v2.0`",`"aud`":`"22222222-2222-2222-2222-222222222222`",`"exp`":$exp}") + '.c2ln'
1..4 | ForEach-Object { Measure-Command { try { Invoke-WebRequest http://localhost:5199/api/auth/me -Headers @{ Authorization = "Bearer $jwt" } -UseBasicParsing } catch {} } | Select-Object TotalSeconds }
```

Watch the first terminal for the `QuotesApi.HttpResilience` lines.

## Files

| File | Change |
|---|---|
| `QuotesApi/QuotesApi.csproj` | + `Microsoft.Extensions.Http.Resilience` **10.11.1** (the .NET 10 line; `dotnet add` picks 11.x, which is built for .NET 11). Version 0.3.0. |
| `QuotesApi/Infrastructure/HttpResilienceExtensions.cs` (new) | `AddResilientHttpClient(name)`: the pipeline above; `HttpClientNames` |
| `QuotesApi/Infrastructure/HttpResilienceOptions.cs` (new) | The defaults + startup validator |
| `QuotesApi/Infrastructure/FinalOutcomeLoggingHandler.cs` (new) | Logs the final failure, never swallows |
| `QuotesApi/Auth/AuthenticationExtensions.cs` | Entra scheme: registers the client and sets `Backchannel` to it |
| `QuotesApi/appsettings.json` | `HttpResilience` section; `"Polly": "Fatal"` log override |
| `.gitignore`, `global.json` | Were missing from the copy. `.gitignore` keeps `.azure/` (azd's generated secrets) out of git. |
| `tests/QuotesApi.Tests/` (new) | xUnit: 5 resilience tests with forced failures + log capture |
| `README.md`, `DAY5_PIECE6_NOTES.md` (new) | This file, plus notes |

Infrastructure (`azure.yaml`, `infra/`), queries and scripts are unchanged from Piece 5.
