# Day 4 · Piece 6 — Azure Application Insights

Piece 5 sent traces to a local Jaeger. This piece also sends the same telemetry to **Azure Application Insights**, for production.

- **Traces, metrics and logs** go to App Insights through the Azure Monitor OpenTelemetry distro (`UseAzureMonitor()`).
- The **connection string comes from Azure Key Vault**. It is never in a file, in source control, or in user secrets.
- Every log line of an authenticated request carries **`UserId`**, so the KQL `customDimensions.UserId == "..."` works.
- **One alert:** the average response time of `POST /api/quotes` is above 500 ms over 5 minutes → email.
- All Azure resources are in code (`infra/main.bicep`). `infra/deploy.ps1` creates them with one command.

The code starts from Day 4 Piece 5 (same API). Tests were not part of this piece, so `tests/` was not copied.

## What changed

| File | Change |
|---|---|
| `QuotesApi/QuotesApi.csproj` | Added `Azure.Monitor.OpenTelemetry.AspNetCore` 1.6.0 (the distro), `Azure.Extensions.AspNetCore.Configuration.Secrets` 1.5.2 (Key Vault as a configuration source) and `Azure.Identity` 1.21.0 (`DefaultAzureCredential`). |
| `QuotesApi/Infrastructure/Telemetry.cs` (new) | The whole OpenTelemetry setup. OTLP traces as before, plus `UseAzureMonitor()` when a connection string exists. Also holds a fix for a log-dropping bug; see "Found while testing". |
| `QuotesApi/Infrastructure/Tracing.cs` | Now holds only the service name and our `ActivitySource`. The setup moved to `Telemetry.cs`. |
| `QuotesApi/Program.cs` | Loads Key Vault into configuration. Calls `AddTelemetry`. Serilog now forwards logs to OpenTelemetry (`writeToProviders: true`). New middleware adds `UserId` to every log line and to the request span. Logs at startup whether App Insights is on. |
| `QuotesApi/appsettings.json` | New empty `KeyVault:Uri`. The real value goes in user secrets (dev) or an app setting (Azure). |
| `infra/main.bicep` (new) | Log Analytics workspace, App Insights, Key Vault + secret, role assignment, action group (email), alert rule. |
| `infra/deploy.ps1` (new) | Deploys the Bicep and saves the vault URI to user secrets. |
| `docs/queries.kql` (new) | Ready-to-run KQL queries, including the one from the task. |
| `global.json` | Pins the .NET 10 SDK, as in earlier pieces. |

## Package name and method name

The task names `Microsoft.Azure.Monitor.OpenTelemetry.AspNetCore` and `AddAzureMonitor()`. The real NuGet package is **`Azure.Monitor.OpenTelemetry.AspNetCore`**, and its method is **`UseAzureMonitor()`**, called on the OpenTelemetry builder:

```csharp
services.AddOpenTelemetry()
    .WithTracing(...)                       // our own spans + OTLP, as in piece 5
    .UseAzureMonitor(o => o.ConnectionString = connectionString);
```

One call turns on all three signals:

| Signal | In App Insights (KQL table) | Where it comes from |
|---|---|---|
| Traces | `requests`, `dependencies` | ASP.NET Core spans, SQL spans, `verify-password` and `rotate-refresh-token` |
| Logs | `traces` | every Serilog / `ILogger` line |
| Metrics | `performanceCounters`, `customMetrics`, standard metrics | request rate and duration, runtime (GC, CPU, memory). Live Metrics is on too. |

## Connection string from Key Vault

```csharp
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());

var azureMonitorConnectionString = builder.Configuration["AzureMonitor:ConnectionString"];
```

- The vault holds the secret **`AzureMonitor--ConnectionString`**. `--` becomes `:`, so the app reads it as `AzureMonitor:ConnectionString`.
- The **vault URI is not a secret**. It goes in user secrets on a dev machine (`deploy.ps1` sets it) or in the app setting `KeyVault__Uri` in Azure.
- **`DefaultAzureCredential`** signs in with the managed identity in Azure, and with `az login` or Visual Studio on a dev machine. No password or key is stored anywhere.
- Access uses RBAC. The reader gets **Key Vault Secrets User**, which can read secret values and nothing else.
- **No `KeyVault:Uri`** (CI, a fresh clone): App Insights is off, the app runs as in piece 5, and startup logs a warning:
  `Application Insights is off: no AzureMonitor:ConnectionString (...)`. A missing connection string doesn't go unnoticed.

### Why SQL is not traced twice

The distro has its own SQL client instrumentation. Piece 5's EF Core instrumentation on top would record each query twice, which means two dependency rows and double the cost. So EF Core instrumentation is only on when App Insights is off. Jaeger-only runs look exactly like piece 5.

## UserId on every log line

The task's query filters on `customDimensions.UserId`. Before this piece, only one log line ("Created quote … for user …") had a `UserId`. Now a middleware right after `UseAuthentication()` adds it to the whole request:

```csharp
var userId = callers.GetOwnerId(context.User);         // "local:7" or "entra:<oid>": the same ID the API stores
Activity.Current?.SetTag("enduser.id", userId);        // App Insights: requests.user_AuthenticatedId
using (LogContext.PushProperty("UserId", userId))      // App Insights: traces.customDimensions.UserId
    await next(context);
```

- The request summary line (`HTTP POST /api/quotes responded 201 …`) is written after the request ends, outside that scope. It gets `UserId` through `EnrichDiagnosticContext`.
- The value is a stable ID, not an email. It is enough to follow one user, and it puts no personal data into telemetry.
- Logs written *before* authentication (the session check during token validation) have no `UserId`. That is expected.

### Serilog → OpenTelemetry

Serilog normally replaces the .NET logging pipeline, so OpenTelemetry would never see a log line. `writeToProviders: true` makes Serilog also hand every event to the registered logging providers, including the OpenTelemetry provider that `UseAzureMonitor()` adds. `builder.Logging.ClearProviders()` comes first. Without it, the built-in console logger would print every line a second time.

## Found while testing: App Insights dropped every log line inside a request

While testing locally (see "How it was verified" below), traces arrived but **no log line written during a request** did. Only startup lines arrived. The cause:

- OpenTelemetry 1.21, which we use since piece 5, marks new traces as `sampled + random` (trace flags `03`, W3C Trace Context Level 2).
- The Azure Monitor exporter only exports a log line inside a trace when the flags are exactly `sampled` (`01`). It reads `03` as "not sampled" and drops the line.
- Proof: the same request sent with a `traceparent` header ending in `-01` exported 16 log lines, and with `-03` it exported 0. The newest exporter (1.10.0) behaves the same.

Fix: a small log processor in `Telemetry.cs`, registered before the exporter, that turns `03` into `01`. Trace and span IDs are unchanged, so logs still link to their request, and unsampled logs (`00`) stay unsampled. After the fix, every log line of the request arrived with its `UserId`. Remove the processor once the exporter accepts the random flag.

## The alert

| Setting | Value |
|---|---|
| Watches | `requests | where name in ("POST /api/quotes/", "POST /api/quotes")` |
| Condition | average `duration` > **500 ms** |
| Window / frequency | the last **5 minutes**, checked every 5 minutes |
| Action | action group `quotesapi-oncall` → **email** (common alert schema) |
| Severity | 2 (warning) |
| Auto-resolve | yes: you get a "Resolved" email once the average is back under 500 ms |

- **Why a log search alert, not a metric alert:** the standard metric *Server response time* can't be split by request name, so it could only watch the whole API. The KQL query watches `POST /api/quotes` alone.
- The request name is `{method} {route}`, and the route of `MapPost("")` in the `/api/quotes` group is `/api/quotes/`, as seen in Jaeger in piece 5. Both spellings are matched, so a small route change can't silently turn the alert off.
- **Only this one pages.** Following the task's rule (alerts only for what needs action), everything else is a query in `docs/queries.kql` or a dashboard: error rates, per-user activity, token reuse.
- Log search alerts run on ingested data, so they can fire a few minutes after the slowdown. That is fine for a 5-minute average.

## Sampling

The distro samples by default: up to **5 traces per second** (rate-limited). Logs inside a dropped trace are dropped with it, so a request's story is always complete or absent. That keeps cost down under load, and averages (and the alert) stay accurate. To change it without code changes:

```
OTEL_TRACES_SAMPLER=microsoft.rate_limited      OTEL_TRACES_SAMPLER_ARG=10     # 10 traces/s
OTEL_TRACES_SAMPLER=microsoft.fixed_percentage  OTEL_TRACES_SAMPLER_ARG=1.0    # keep everything
```

## Set it up

Needs the Azure CLI signed in to a **subscription**. A "tenant level account" without a subscription can't create resources.

```powershell
cd day-4/piece-6/infra
az login
./deploy.ps1 -AlertEmail you@example.com                 # resource group rg-quotesapi, region centralindia
```

The script:

1. Creates the resource group.
2. Deploys `main.bicep`: workspace, App Insights, Key Vault with the `AzureMonitor--ConnectionString` secret, Key Vault Secrets User for **you**, action group, alert.
3. Saves `KeyVault:Uri` to the API's user secrets.

Azure sends an email asking you to confirm you were added to the action group.

**In production (App Service / Container Apps):** turn on the app's system-assigned managed identity. Deploy the Bicep again with `keyVaultReaderPrincipalId=<identity object id> keyVaultReaderPrincipalType=ServicePrincipal`, and set the app setting `KeyVault__Uri`. The code doesn't change.

## Try it

```powershell
cd day-4/piece-6/QuotesApi
dotnet run --launch-profile http
#   [INF] QuotesApi: Application Insights is on: traces, metrics and logs are exported to Azure Monitor
```

Log in, create a quote in Swagger (`http://localhost:5235/swagger`), then in the portal open **App Insights → Logs** (data appears within 1–3 minutes):

```kusto
traces
| where timestamp > ago(15m)
| where customDimensions.UserId == "local:1"
| order by timestamp asc
```

`docs/queries.kql` has more: a user's requests, a full trace from a console `TraceId`, the alert's query as a chart, and the slowest SQL inside slow `POST /api/quotes` calls.

To see the alert fire, push the average above 500 ms. For example, run many `POST /api/quotes` calls while SQL Server is busy, or lower `createQuoteThresholdMs` in the Bicep for a test run.

## How it was verified

No Azure subscription was available, so the exporter was tested end to end against a local stand-in for the App Insights ingestion endpoint (`IngestionEndpoint=http://127.0.0.1:5999/` in a throwaway connection string, set through an environment variable). Results for one `POST /api/quotes`:

- `RequestData` `POST /api/quotes/`, 201, `ai.user.authUserId = local:1`
- 2 × `RemoteDependencyData` type `SQL`: each query once, not twice
- `MessageData` for every log line of the request, including `Created quote 7 for user "local:1"`, each with `UserId = local:1` and `TraceId` = the request's `operation_Id`
- The console showed each line once (no duplicate console logger)

`main.bicep` compiles and passes `az bicep lint` with no warnings. It has not been deployed from here.
