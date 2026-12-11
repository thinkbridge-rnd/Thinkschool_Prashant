# Day 5 · Piece 3 — Azure Container Apps fundamentals

QuotesApi, the image from Piece 2 built with `dotnet publish` and no Dockerfile, now runs on **Azure Container Apps**: serverless containers with autoscale, revisions, ingress and built-in logging, backed by **Azure SQL**.

**Live:** https://quotes-api.orangeplant-435071ac.centralindia.azurecontainerapps.io/health · `/swagger` · `/api/quotes`

## What was created and why

```
Resource group  thinkschool-rg  (centralindia)
├── Container Apps environment  thinkschool-env      shared boundary: network, DNS domain, logging (Consumption plan)
│   ├── Log Analytics workspace  workspace-thinkschoolrgk8m8   where every container's stdout + platform events go
│   └── Container app  quotes-api                    one image + ingress + scale rule + secrets
│       ├── revision quotes-api--0000001  (blue)     deactivated after the switch
│       └── revision quotes-api--green    (green)    100 % of traffic
├── Container registry  thinkschoolacrb3891e        Basic, admin user OFF: the app pulls with its managed identity
└── SQL server  thinkschool-sql-b3891e               database QuotesApi: serverless, Azure SQL FREE offer
```

| Piece | Why |
|---|---|
| **Resource group** | One container for everything this piece creates, so `az group delete` removes it all. |
| **Environment** | The logical boundary from the task. Apps in one environment share a virtual network, an internal DNS domain (`orangeplant-435071ac.centralindia.azurecontainerapps.io`) and one Log Analytics workspace. |
| **Container app** | One deployment of one image with a scale rule. It holds the ingress, secrets, scale settings and revisions. |
| **Azure Container Registry** | Container Apps pulls images from a registry; the local Docker daemon isn't reachable from Azure. The .NET SDK pushes straight to it, still with no Dockerfile. |
| **Managed identity for the registry** | `--registry-identity system` gives the app its own Azure identity with `AcrPull` on the registry, so there are no registry passwords anywhere. |
| **Azure SQL (free offer)** | The app needs SQL Server, as it did in Piece 2. Free offer: 100,000 vCore-seconds and 32 GB per month. When used up it **pauses until next month instead of billing**. Serverless: it pauses itself after 60 min idle. |

## The `az containerapp create` flags used

From `infra/deploy.ps1`:

```powershell
az containerapp create -n quotes-api -g thinkschool-rg --environment thinkschool-env `
  --image thinkschoolacrb3891e.azurecr.io/quotes-api:0.1.0 `
  --registry-server thinkschoolacrb3891e.azurecr.io --registry-identity system `
  --ingress external --target-port 8080 `
  --cpu 0.5 --memory 1.0Gi `
  --min-replicas 0 --max-replicas 3 `
  --scale-rule-name http-concurrency --scale-rule-type http --scale-rule-http-concurrency 20 `
  --secrets sql-connection=<...> sql-password=<...> jwt-signing-key=<...> `
  --env-vars ConnectionStrings__Quotes=secretref:sql-connection Jwt__SigningKey=secretref:jwt-signing-key
```

| Flag | Value | Why |
|---|---|---|
| `--ingress external` | public | A public HTTPS URL. Azure provides the TLS certificate; the app itself still speaks plain HTTP. `internal` would make it reachable only inside the environment. |
| `--target-port` | `8080` | The port the container listens on. The .NET 8+ base images set `ASPNETCORE_HTTP_PORTS=8080`; a wrong port means the ingress can't reach the app and probes fail. |
| `--registry-server` + `--registry-identity system` | ACR + managed identity | Pull the private image without a registry password. |
| `--cpu` / `--memory` | 0.5 vCPU / 1 GiB | A valid Consumption-plan pair; plenty for this API. |
| `--min-replicas 0` | scale to zero | No traffic means no replicas and no compute cost. The price is a **cold start** on the next request. |
| `--max-replicas 3` | ceiling | Caps cost and the number of SQL connections. |
| `--scale-rule-type http` + `--scale-rule-http-concurrency 20` | autoscale trigger | KEDA adds a replica for every ~20 concurrent requests. Other rule types include queue length (Service Bus, Storage queue), CPU/memory, cron or any KEDA scaler. |
| `--secrets` | 3 secrets | Stored encrypted in the app. They never appear in the revision template or in `az containerapp show`. |
| `--env-vars ...=secretref:` | config from secrets | `ConnectionStrings__Quotes` and `Jwt__SigningKey` override appsettings.json, as in Piece 2, but the values come from secrets. |

**Code change: one file.** `/health` now also returns `revision` and `replica`, read from `CONTAINER_APP_REVISION` and `CONTAINER_APP_REPLICA_NAME`, which Container Apps sets in every container. That's how the traffic split below is visible from outside.

## Revisions: immutable snapshots, blue-green

A **revision** is an immutable snapshot of the app's template: image + env vars + scale settings. Any template change creates a new revision; ingress, secrets and traffic weights are app-level and don't. In **multiple** revision mode, several revisions run side by side and the ingress splits traffic between them by weight.

What was done (real output):

```powershell
az containerapp revision set-mode -n quotes-api -g thinkschool-rg --mode multiple
az containerapp revision label add  -n quotes-api -g thinkschool-rg --revision quotes-api--0000001 --label blue
az containerapp update -n quotes-api -g thinkschool-rg --revision-suffix green --set-env-vars DEPLOYMENT_SLOT=green
az containerapp revision label add  -n quotes-api -g thinkschool-rg --revision quotes-api--green --label green
az containerapp ingress traffic set -n quotes-api -g thinkschool-rg --revision-weight quotes-api--0000001=50 quotes-api--green=50
```

```
Revision             Active    Traffic    Replicas    Health
quotes-api--0000001  True      50         1           Healthy
quotes-api--green    True      50         1           Healthy
```

20 calls to `/health`, counted by the `revision` field: **green 12, blue 8**. Both revisions served at the same time.

Each label also gets its **own URL**, which always reaches that revision. You can test green before it gets any public traffic:

```
https://quotes-api---blue.orangeplant-435071ac.centralindia.azurecontainerapps.io/health   → quotes-api--0000001
https://quotes-api---green.orangeplant-435071ac.centralindia.azurecontainerapps.io/health  → quotes-api--green
```

The switch, then retiring blue:

```powershell
az containerapp ingress traffic set -n quotes-api -g thinkschool-rg --label-weight green=100 blue=0
az containerapp revision deactivate -n quotes-api -g thinkschool-rg --revision quotes-api--0000001
```

10 calls afterwards: **green 10**. Rolling back is the reverse: activate blue and set `blue=100`.

- **Blue-green:** run both, test green on its label URL, then switch 0 → 100.
- **Canary:** move the weight in steps, e.g. 90/10, then 50/50, then 0/100, watching errors and latency at each step.

## Autoscale: measured

3,000 requests to `/api/quotes`, 100 concurrent (`curl --parallel`), took 17.1 s. The HTTP rule scaled the revision from **1 to 3 replicas** (the maximum):

```
Replica                             Created               State
quotes-api--green-5899d685b7-xgkgc  2026-12-11T06:39:30Z  Running      ← the replica already serving
quotes-api--green-5899d685b7-q6chd  2026-12-11T06:41:01Z  Running      ← added by the scale rule
quotes-api--green-5899d685b7-bh6vk  2026-12-11T06:41:01Z  NotRunning   ← added by the scale rule, still starting
```

After 300 s with no traffic (`cooldownPeriod`), it scales back down to **0**.

**Cold start:** the very first request after deployment waited about 3 minutes. That covered starting a replica, waking the serverless database and creating the tables on a brand-new database (the app runs EF Core migrations before it accepts requests). Later cold starts take seconds, plus up to ~1 minute if the database has auto-paused. If that matters, set `--min-replicas 1`, which costs an always-on replica.

## Built-in observability

No code or SDK was added. The environment sends everything to its Log Analytics workspace (portal: **thinkschool-env → Logs**, or the app's **Log stream**):

```kusto
// Console output (our Serilog lines) per revision
ContainerAppConsoleLogs_CL
| where ContainerAppName_s == 'quotes-api'
| summarize lines = count() by RevisionName_s
```

| Revision | Lines |
|---|---:|
| quotes-api--green | 6,044 (includes the load test) |
| quotes-api--0000001 | 24 |

```kusto
// Platform events: pulls, starts, probes, scaling, revision changes
ContainerAppSystemLogs_CL
| where ContainerAppName_s == 'quotes-api'
| summarize events = count() by Reason_s
```

Events seen: `PulledImage`, `ContainerStarted`, `ContainerAppReady`, `RevisionUpdate`, `RollingRevisionCompleted`, `KEDAScalersStarted`, `RevisionDeactivating`, and some start-up `ProbeFailed`. Those are all expected:
- **Most `ProbeFailed` (81)** came from `quotes-api--ou5030d`. With `--registry-identity system`, `az` first creates a placeholder revision to obtain the identity, then replaces it with the real image.
- **A few `StartUp` probe failures** on the real revisions: the default TCP startup probe checks port 8080 before the app opens it, because migrations run first. It passes as soon as the app listens.

Live tail from a terminal: `az containerapp logs show -n quotes-api -g thinkschool-rg --follow`.

## Files

| File | |
|---|---|
| `infra/deploy.ps1` (new) | The whole deployment, re-runnable: re-running reuses the names and secrets. `-ImageTag 0.2.0` builds, pushes and rolls out a new revision. |
| `docs/create-environment.ps1` (new) | The `az` commands for the resource group + environment. |
| `docs/env-show.json` (new) | Output of `az containerapp env show` (subscription ID and email replaced by placeholders). |
| `infra/cleanup.ps1` (new) | `az group delete`: removes everything and stops all charges. |
| `QuotesApi/Extensions/HealthEndpointExtensions.cs` | + `revision`, `replica` in `/health`. |
| `global.json` | Pins SDK 10 (this machine also has SDK 11 preview). |
| Everything else in `QuotesApi/` | Unchanged from Piece 2. |

**Removed from the Piece 2 copy:**
- `.env`: a copy of local secrets, not needed here, and there was no `.gitignore` to keep it out of git.
- `compose.yaml`: local Docker only.
- `docs/queries.kql`, `infra/main.bicep`, `infra/deploy.ps1`: the old App Insights and Key Vault setup from Day 4 Piece 6.

## Run it yourself

```powershell
az login
cd day-5/piece-3
./infra/deploy.ps1                 # ~10 min the first time; prints the URL at the end
curl.exe https://<fqdn>/health      # first call: cold start, can take a few minutes
```

A new version as a canary:

```powershell
./infra/deploy.ps1 -ImageTag 0.2.0   # in multiple-revision mode the new revision starts at 0 % traffic
az containerapp revision list -n quotes-api -g thinkschool-rg -o table
az containerapp ingress traffic set -n quotes-api -g thinkschool-rg --revision-weight quotes-api--green=90 <new revision>=10
```

Useful commands:

```powershell
az containerapp revision list -n quotes-api -g thinkschool-rg -o table
az containerapp replica list  -n quotes-api -g thinkschool-rg -o table
az containerapp ingress traffic show -n quotes-api -g thinkschool-rg -o table
az containerapp logs show -n quotes-api -g thinkschool-rg --follow
```

## Cost and cleanup

| Resource | Cost |
|---|---|
| Container app (Consumption, min 0) | Covered by the monthly free grant (180,000 vCPU-s, 360,000 GiB-s, 2M requests) at this usage |
| Azure SQL (free offer) | $0. Pauses instead of billing when the free limit is used up |
| Log Analytics | Pay per GB ingested; a few MB here |
| Container registry Basic | **~$5/month**, the only fixed cost |

When you're done: `./infra/cleanup.ps1` (or `az group delete -n thinkschool-rg --yes`).

**Known limits (kept simple on purpose for "fundamentals"):**
- The SQL login is the server admin with a password, kept only as a Container App secret. The next step would be Entra-only auth with the app's managed identity, which needs no password at all.
- Production has no seeded user, so `/api/auth/login` has no account to log in with. Anonymous endpoints (`/health`, `GET /api/quotes`, `/swagger`) work.
- No Key Vault or App Insights in Azure. Logs go to Log Analytics only.
