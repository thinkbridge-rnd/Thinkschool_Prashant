# Day 5 · Piece 5 — Verify in Application Insights with your first KQL

The app has emitted OpenTelemetry since Day 4: traces, metrics and logs. This piece sends that telemetry from the **deployed** container app (Piece 4, `quotes-api-azd`) to **Application Insights**. You then read it with KQL: request count, p50 and p99 per endpoint.

> **Status:** code and infrastructure are ready and checked locally. Azure ingestion for this setup is **not verified yet**. You deploy it yourself (below), then confirm with the checks in [Verify telemetry is arriving](#verify-telemetry-is-arriving).

## How it works

```
QuotesApi (container)                                       Application Insights "QuoteApi"
  OpenTelemetry SDK                                          (existing, rg QuotesApi-Insights,
   ├─ ASP.NET Core instrumentation ─┐                         workspace-based)
   ├─ HttpClient instrumentation ───┤  Azure Monitor             ├─ requests      one row per HTTP request
   ├─ SQL (SqlClient, from distro) ─┼─ exporter ───────────────► ├─ dependencies  SQL calls
   ├─ own spans (Tracing.cs) ───────┤  (Azure.Monitor.           ├─ traces        ILogger / Serilog lines
   └─ logs + metrics ───────────────┘   OpenTelemetry.AspNetCore)└─ customMetrics / performanceCounters
                ▲
   APPLICATIONINSIGHTS_CONNECTION_STRING  ← Container App env var ← secretRef ← secret "appinsights-connection"
                                                                              ← Bicep reads it from the EXISTING resource
```

| Part | Before this piece | Now |
|---|---|---|
| Exporter | `Azure.Monitor.OpenTelemetry.AspNetCore` 1.6.0 (Day 4), on only if `AzureMonitor:ConnectionString` came from Key Vault | Same package. Also turns on from the standard **`APPLICATIONINSIGHTS_CONNECTION_STRING`**. |
| Locally, no connection string | OTLP to Jaeger only | Unchanged: a warning `Application Insights is off`, and the app works normally (checked). |
| Container app | `ConnectionStrings__Quotes` and `Jwt__SigningKey` from secrets | Both unchanged, plus `APPLICATIONINSIGHTS_CONNECTION_STRING` from a third secret |
| App Insights resource | Day 4's `QuoteApi` existed | **Reused**: Bicep reads it as an `existing` resource and creates no new one |

**No new NuGet packages.** See [DAY5_PIECE5_NOTES.md](DAY5_PIECE5_NOTES.md) for every change and the reasons behind it.

## Deploy (manual, after review)

```powershell
cd D:\thinkSchool\day-5\piece-5

# 1. The azd environment from Piece 4 (copied into .azure/). Check it is the right one:
azd env list
azd env get-values | Select-String "AZURE_ENV_NAME|AZURE_LOCATION|EXISTING_"

# 2. Point it at the existing Application Insights (new values in this piece):
azd env set EXISTING_APPLICATIONINSIGHTS_NAME QuoteApi
azd env set EXISTING_APPLICATIONINSIGHTS_RG   QuotesApi-Insights

# 3. Optional: see what will change before it changes
azd provision --preview

# 4. Provision + build + deploy
azd up
```

Expected in `azd provision --preview`: **one modification**, the container app `quotes-api-azd` (a new secret and env var). Nothing else is created.

If `EXISTING_APPLICATIONINSIGHTS_NAME` is not set, the template deploys **without** App Insights. The app still works; it just doesn't export.

## Generate traffic

```powershell
cd D:\thinkSchool\day-5\piece-5
./scripts/generate-traffic.ps1            # 15 rounds: /health, /api/quotes (2 variants), a 404, a 401
./scripts/generate-traffic.ps1 -Rounds 40
```

Or by hand:

```powershell
$U = "https://quotes-api-azd.orangeplant-435071ac.centralindia.azurecontainerapps.io"
Invoke-RestMethod "$U/health"                                  # wait for version 0.2.0
1..20 | ForEach-Object {
    Invoke-WebRequest "$U/health"     -UseBasicParsing | Out-Null
    Invoke-WebRequest "$U/api/quotes" -UseBasicParsing | Out-Null
}
```

**POST /api/quotes** needs a bearer token. In Azure the app runs as `Production`, where no seed user is created, so there is normally **no account to log in with**, and POST returns 401. If you do have an account, `./scripts/generate-traffic.ps1 -Email you@example.com` asks for the password with `Read-Host -AsSecureString`, keeps the token in memory, and never prints it.

## Run the KQL in the Azure portal

1. **Open Application Insights:** portal.azure.com → search **Application Insights** → **QuoteApi** (resource group `QuotesApi-Insights`).
2. **Open Logs:** left menu **Monitoring → Logs**. Close the "Queries" pop-up if it opens. Switch the editor from **Simple mode** to **KQL mode** (top right).
3. **Run the query:** paste [`queries/requests-performance.kql`](queries/requests-performance.kql), keep the time range at **Set in query**, and click **Run**.

```kusto
requests
| where timestamp > ago(30m)
| summarize
    count(),
    p50 = percentile(duration, 50),
    p99 = percentile(duration, 99)
    by name
| order by p99 desc
```

### Reading the result

| Column | Meaning | How to read it |
|---|---|---|
| `name` | The route: `GET /health`, `GET /api/quotes`, `GET /api/quotes/{id}` … | One row per endpoint. Routes are templates, so `/api/quotes/1` and `/api/quotes/2` share a row. |
| `count_` | Requests **stored** in the last 30 min | Traffic per endpoint. The exporter samples (rate-limited to about 5 traces/s by default). Under heavy load use `sum(itemCount)` for the true count. |
| `p50` (ms) | Median duration: half the requests were faster | The **typical** experience |
| `p99` (ms) | 99 % were faster, 1 % slower | The **tail**: cold starts, a paused SQL database waking up, GC pauses. Sorted by p99 so the worst tail is on top. |

- **p99 much larger than p50** means occasional slow requests, not a slow endpoint. Here that is usually scale-from-zero or SQL auto-resume on the first call.
- **p50 high too** means the endpoint itself is slow. Day 5 Piece 1's KQL (own-code time vs dependency time) finds why.
- **Shared resource:** `QuoteApi` also gets Day 4 local runs. To see only the deployed app, add `| where url has "quotes-api-azd"` before `summarize` (the request URL holds the app's host name; `cloud_RoleInstance` is a random per-process id, so it can't tell them apart).

### Save it for re-use

- **As a saved query:** in Logs → **Save** → **Save as query** → name `requests-performance`, category `QuotesApi` → Save. It then appears under **Queries → Saved queries**.
- **As a function**, callable like a table:
  1. Open the workspace that stores QuoteApi's data: QuoteApi → **Overview → Workspace** link (`DefaultWorkspace-…-CID`) → **Logs**.
  2. Paste [`queries/requests-performance-function.kql`](queries/requests-performance-function.kql). In the workspace the table is called `AppRequests`, with columns `TimeGenerated`, `DurationMs` and `Name`.
  3. **Save → Save as function** → name `EndpointLatency`, category `QuotesApi` → Save.
  4. Use it: `EndpointLatency` or `EndpointLatency | where count_ > 10`.

  If App Insights Logs offers **Save as function** directly, that works too: it stores the function in the same workspace.

## Verify telemetry is arriving

Ingestion is not instant: allow **2–5 minutes** after the traffic (first data after a new deploy can take up to ~10 minutes).

1. **The app says the exporter is on.** In the portal: quotes-api-azd → **Log stream**, or:
   ```powershell
   az containerapp logs show -n quotes-api-azd -g rg-thinkschool-azd --tail 50 | Select-String "Application Insights"
   ```
   Expected: `Application Insights is on: traces, metrics and logs are exported to Azure Monitor`.
2. **Live Metrics (seconds, not minutes):** QuoteApi → **Investigate → Live metrics**. Run the traffic script and watch incoming requests.
3. **Raw rows:** in Logs, run
   ```kusto
   requests | where timestamp > ago(30m) | where url has "quotes-api-azd" | take 20
   ```
4. **The task query** returns rows for `GET /health` and `GET /api/quotes` with real p50 and p99 values.
5. **Transaction search:** QuoteApi → **Investigate → Search**. Click a request to see its SQL dependency in the end-to-end view.

## Troubleshooting: no telemetry

| Symptom | Check | Fix |
|---|---|---|
| Log says `Application Insights is off` | `az containerapp show -n quotes-api-azd -g rg-thinkschool-azd --query "properties.template.containers[0].env[].name"`: is `APPLICATIONINSIGHTS_CONNECTION_STRING` listed? | Set the two `EXISTING_APPLICATIONINSIGHTS_*` values, then `azd provision` or `azd up` |
| Env var present, still nothing | `azd env get-values` shows the right name and resource group? `/health` shows version **0.2.0** (the new code)? | Wrong name: fix it and provision again. Old version: `azd deploy`. |
| `requests` empty, Live Metrics shows data | Ingestion delay | Wait 5–10 minutes. Widen the range: `ago(2h)`. |
| Rows only from your PC | Local runs share QuoteApi (Day 4) | Filter with `url has "quotes-api-azd"`, as above |
| Nothing at all, app at 0 replicas | No replica means no telemetry | Run the traffic script. The first call wakes the app (up to ~2 min). |
| You're looking at a different App Insights | QuoteApi → **Overview → Connection String** vs the app's secret: `az containerapp secret show -n quotes-api-azd -g rg-thinkschool-azd --secret-name appinsights-connection` | Re-run `azd provision` with the right `EXISTING_APPLICATIONINSIGHTS_*` |
| `azd provision` fails with `ResourceNotFound` | The name or resource group is misspelled | `az resource list --resource-type Microsoft.Insights/components -o table` |

## Files

| File | |
|---|---|
| `QuotesApi/Infrastructure/Telemetry.cs` | + `APPLICATIONINSIGHTS_CONNECTION_STRING`, `GetConnectionString()` |
| `QuotesApi/Program.cs` | Uses `Telemetry.GetConnectionString`; clearer "off" warning |
| `QuotesApi/Infrastructure/ConfigurationSecretsGuard.cs` | Refuses `APPLICATIONINSIGHTS_CONNECTION_STRING` in appsettings*.json |
| `QuotesApi/QuotesApi.csproj` | Version 0.2.0, so `/health` shows the new build is live |
| `infra/main.bicep`, `infra/resources.bicep`, `infra/main.parameters.json` | Reuse the existing App Insights; secret + env var |
| `queries/requests-performance.kql` (new) | The task's query |
| `queries/requests-performance-function.kql` (new) | The same query for the workspace, to save as function `EndpointLatency` |
| `scripts/generate-traffic.ps1` (new) | Traffic generator, no secrets printed |
| `DAY5_PIECE5_NOTES.md` (new) | Changes, lessons, risks |

Everything else is unchanged from Piece 4. `QuotesApi/azure.yaml`, `QuotesApi/infra/`, `QuotesApi/infra-backup/` and `QuotesApi/next-steps.md` are your own `azd init` experiment, copied as-is and not used by the root azd project.
