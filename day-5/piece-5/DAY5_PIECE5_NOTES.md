# Day 5 Piece 5 — notes

## What I found first (inspection)

- **OpenTelemetry was already complete** (`QuotesApi/Infrastructure/Telemetry.cs`, Day 4 Pieces 5–6):
  - Tracing: ASP.NET Core, HttpClient, our own `ActivitySource` (`Tracing.cs`), OTLP exporter.
  - EF Core instrumentation **only when Azure Monitor is off**. The Azure Monitor distro already traces SQL through its built-in SqlClient instrumentation, so EF Core spans on top would record every query twice.
  - Azure Monitor: `UseAzureMonitor(...)` from **Azure.Monitor.OpenTelemetry.AspNetCore 1.6.0** exports traces, metrics and logs. A log processor fixes the trace-flags mismatch that dropped request logs.
- **The only gap:** the exporter switched on only when `AzureMonitor:ConnectionString` was set, a key that came from Key Vault (Day 4). The container app has no Key Vault, and the standard variable `APPLICATIONINSIGHTS_CONNECTION_STRING` was ignored.
- **Infrastructure:** the root `azure.yaml` + `infra/` (Piece 4) owns the container app's secrets and env vars. `QuotesApi/azure.yaml` + `QuotesApi/infra/` is a separate deploy-only azd experiment that only references existing resources, so it can't set env vars. The change therefore goes in the root `infra/`.
- **Application Insights already exists:** `QuoteApi` (rg `QuotesApi-Insights`, centralindia, workspace-based, Day 4). So it is reused, not created.

## What changed and why

| Change | Why |
|---|---|
| `Telemetry.GetConnectionString()`: `AzureMonitor:ConnectionString`, otherwise `APPLICATIONINSIGHTS_CONNECTION_STRING` | The standard name used by Azure, azd templates and the distro's docs. The Key Vault key still wins, so Day 4's setup keeps working. |
| `Program.cs` uses it; the "off" warning names both keys | One place decides; the warning says exactly what to set. |
| `ConfigurationSecretsGuard`: `APPLICATIONINSIGHTS_CONNECTION_STRING` added | The connection string carries the ingestion key, so it is refused in appsettings*.json like the other secrets. |
| Bicep: `existing` App Insights (`EXISTING_APPLICATIONINSIGHTS_NAME` / `_RG`) | Reuse, never duplicate. An empty name means no App Insights rather than a new one. |
| Bicep: secret `appinsights-connection` + env var via `secretRef`, **appended** with `concat()` | The SQL and JWT entries are untouched. The value never appears in the revision template or in git. |
| Version 0.2.0 | `/health` shows when the new build is live, which is the first thing to check when telemetry is missing. |
| `queries/*.kql`, `scripts/generate-traffic.ps1`, README | The task's query, its workspace or function form, and repeatable traffic. |

**NuGet packages added:** none. `Azure.Monitor.OpenTelemetry.AspNetCore` 1.6.0 has been referenced since Day 4.

**Checked locally (Production mode, SQL Server from Piece 2's container):**
- **No connection string:** `WRN Application Insights is off: neither AzureMonitor:ConnectionString nor APPLICATIONINSIGHTS_CONNECTION_STRING is set`. `/health` 200 (database Healthy, version 0.2.0), `/api/quotes` 200.
- **Dummy `APPLICATIONINSIGHTS_CONNECTION_STRING`** (all-zero key, local endpoint, nothing sent to Azure): `INF Application Insights is on …`. `/health` 200, `/api/quotes` 200.
- `dotnet build`: 0 warnings, 0 errors. `az bicep build`: OK (one known false-positive warning about `uniqueString` length).
- **Not verified:** ingestion into `QuoteApi` from the deployed app. That needs your `azd up`.

## What I learned

- In **workspace-based** App Insights, the same data has two names. In App Insights Logs it is `requests` (`timestamp`, `duration`, `name`); in the Log Analytics workspace it is `AppRequests` (`TimeGenerated`, `DurationMs`, `Name`). A saved function lives in the workspace, so its body must use the workspace names.
- `percentile()` over `duration` gives latency the user actually feels. `avg` hides the tail: one 3-second cold start barely moves the average but **is** the p99.
- With scale-to-zero (min 0 replicas), the first request after idle includes replica start + SQL serverless resume. Expect p99 ≫ p50 at low traffic. That is a platform effect, not slow code.
- `count_` is the **stored** row count. The distro samples (rate-limited by default), so under load `sum(itemCount)` is the real request count.
- `cloud_RoleInstance` is a random id per process: `AddService()` generates `service.instance.id`. To separate the deployed app from local runs in a shared App Insights, filter on `url`, or set `OTEL_RESOURCE_ATTRIBUTES=deployment.environment=azure`.

## What could break

| Risk | Effect | Mitigation |
|---|---|---|
| `EXISTING_APPLICATIONINSIGHTS_*` not set before `azd provision` / `azd up` | Bicep defines the whole app, so a provision **without** these values drops the App Insights secret and env var. Telemetry goes off silently, apart from the startup warning. | Set both values once in the azd env (stored in `.azure/`). Check the startup log line. |
| `QuoteApi` deleted or renamed | `azd provision` fails with ResourceNotFound | Update the azd env values |
| Shared App Insights (local Day 4 runs + Azure) | Mixed numbers in the query | Filter `url has "quotes-api-azd"` |
| Sampling | `count_` lower than real traffic under load | `sum(itemCount)`, or tune `OTEL_TRACES_SAMPLER_ARG` |
| OTLP exporter still on in Azure (pre-existing) | It tries `localhost:4317`, finds no collector and drops the spans quietly. App Insights is unaffected. | Could be gated on `OTEL_EXPORTER_OTLP_ENDPOINT` later; left unchanged to avoid rewriting working code |
| Cost | App Insights/Log Analytics bill per GB ingested | A few MB for this exercise; the daily cap can be set on the workspace |
| Running `azd` from `QuotesApi/` instead of `piece-5/` | That deploy-only project builds and deploys the image, but never sets the App Insights env var | Run azd from `day-5/piece-5` |

## Azure changes made during the first attempt (before the instruction not to deploy)

Before the revised instructions arrived, an `azd up` was run from this folder with an earlier version of the Bicep. That version **created** App Insights instead of reusing one. As a result, Azure currently holds:

- `appi-5tfm2zqx4orac` (Application Insights), `log-5tfm2zqx4orac` (Log Analytics, containing a saved function `EndpointLatency`) and the alert rule `Failure Anomalies - appi-5tfm2zqx4orac`, all in `rg-thinkschool-azd`. These **duplicate** `QuoteApi`.
- `quotes-api-azd` runs version 0.2.0 with `APPLICATIONINSIGHTS_CONNECTION_STRING` pointing at `appi-5tfm2zqx4orac`. The SQL and JWT secrets are intact.

Running `azd up` with the current Bicep switches the app to `QuoteApi`, but **does not delete** those three resources, because azd provisions in incremental mode. Remove them afterwards (commands in the final response / README hand-off).
