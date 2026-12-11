# Day 5 Piece 6 — notes

## What changed and why

| Change | Why |
|---|---|
| `Microsoft.Extensions.Http.Resilience` 10.11.1 | Polly v8 as an `HttpClient` handler (`AddResilienceHandler`), the package the task names. 10.x matches .NET 10. |
| Named client `entra-id-metadata` → `JwtBearerOptions.Backchannel` (Entra scheme) | The only outbound HTTP call the API makes itself. Without a `Backchannel`, JwtBearer creates a plain `HttpClient` with no retry and a 60 s timeout. |
| Pipeline: total timeout → retry → circuit breaker → attempt timeout | The task wants a 10 s **total** timeout. A single timeout placed last would apply per attempt, so there is an outer total and an inner per-attempt timeout (the standard handler's layout). |
| `MinimumThroughput = 5` | Polly's default of 100 would never be reached by a call made a few times per hour, so the breaker could never open |
| `HttpResilienceOptions` + validator | The task's defaults in one place, overridable per environment, with impossible combinations rejected at startup |
| `FinalOutcomeLoggingHandler` | JwtBearer converts "keys unavailable" into a 401 and logs it at Information level only. This handler makes the final failure an Error, and rethrows. |
| Own log messages + `"Polly": "Fatal"` | Every retry, timeout and circuit change is logged once, readably, instead of twice with a stack trace per attempt |
| `SocketsHttpHandler { PooledConnectionLifetime = 5 min }`, `HttpClient.Timeout = Infinite` | JwtBearer keeps the client for the app's lifetime, so recycling connections keeps DNS fresh. The pipeline owns the timeouts, so the 100 s default can't interfere. |
| `.gitignore` (+ `global.json`) | Missing from the copy. Without it, `.azure/` with azd's generated SQL password and JWT key would be committed. |

## What I learned

- **Order is semantics in Polly v8.** The first strategy added is the outermost. "Retry, then timeout" means a timeout **per attempt**; "timeout, then retry" means a timeout for **everything**.
- **Circuit breaker inside retry** counts each attempt. Once open, it throws `BrokenCircuitException`, which the HTTP retry doesn't retry, so callers fail in 0 ms instead of waiting out 10 s of doomed retries. That protects both the dependency and our own threads.
- **The defaults are tuned for busy services.** `MinimumThroughput = 100` per 30 s is fine for a high-traffic API and useless for a rarely called one.
- **Not every error should be retried.** The HTTP retry's default `ShouldHandle` retries 5xx, 408, 429 and network errors, but not 400, 401, 403 or 404, because those come back the same. That was confirmed against the real Entra endpoint (400, no retries).
- **Libraries can hide failures.** JwtBearer turns an Entra outage into "invalid token" (IDX10500, Information level). Logging at the HTTP layer, outside the pipeline, catches failures no matter which library made the call.
- **Jitter matters at scale:** many replicas retrying on the same exponential schedule hit the recovering service at the same instants.

## What could break

| Risk | Effect | Mitigation |
|---|---|---|
| Entra ID down at startup (no keys cached yet) | Every Entra token is rejected with **401** (not 503) until a download succeeds. Once keys are cached, the configuration manager refreshes them every 12 h by default and keeps the last good keys if a refresh fails, so a short outage later is usually invisible. | The `FinalOutcomeLoggingHandler` Error line + an alert on it. Returning 503 instead of 401 would need a custom `OnAuthenticationFailed` and is left out. |
| Circuit open | For 15 s, every **first-time** key fetch fails instantly | Intended: fail fast. Keys already cached keep working. |
| Retrying a non-idempotent call | A future POST client would be retried and could run twice | This pipeline is used for GETs only. For POST, disable retry or use idempotency keys. |
| `"Polly": "Fatal"` | A future client registered **without** `AddResilientHttpClient` would get no Polly log lines | Always register outbound clients with `AddResilientHttpClient` |
| Wrong `HttpResilience` values in an env var | App refuses to start | Intended (ValidateOnStart); the error message lists the bad setting |
| Entra not configured in Azure today | The pipeline is dormant in the deployed app: no `EntraId__TenantId` / `__ClientId` are set there | Set them (container app env vars) when the SPA flow goes live |
| Test token in the README | It is unsigned and only works against the fake tenant on localhost | It can never pass validation |

## Deploy (manual)

Nothing changes in the infrastructure. Building and deploying the new image is enough:

```powershell
cd D:\thinkSchool\day-5\piece-6
azd env get-values | Select-String "AZURE_ENV_NAME|EXISTING_"   # same azd environment as Piece 5
azd deploy
Invoke-RestMethod https://quotes-api-azd.orangeplant-435071ac.centralindia.azurecontainerapps.io/health   # version 0.3.0
```
