# Day 5 · Piece 2 — Container image from `dotnet publish` (no Dockerfile)

.NET 10 can build a container image itself. There is no Dockerfile, no `FROM mcr.microsoft.com/dotnet/aspnet` and no multi-stage build:

```powershell
cd day-5/piece-2/QuotesApi
dotnet publish --os linux --arch x64 /t:PublishContainer
# Building image 'quotes-api' with tags '0.1.0' on top of base image 'mcr.microsoft.com/dotnet/aspnet:10.0-alpine-extra'.
# Pushed image 'quotes-api:0.1.0' to local registry via 'docker'.
```

The code is a copy of Day 4 Piece 7: configuration with the options pattern, Key Vault, App Insights and Jaeger tracing.

## What changed and why

| File | Change | Why |
|---|---|---|
| `QuotesApi/QuotesApi.csproj` | `ContainerRepository` = `quotes-api`, `ContainerImageTag` = `0.1.0`, `ContainerBaseImage` = `aspnet:10.0-alpine-extra`, `Version` = `0.1.0` | Tells `/t:PublishContainer` the image name, tag and base image. `Version` makes `/health` report the same 0.1.0. |
| `QuotesApi/QuotesApi.csproj` | + `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | Lets `/health` check that SQL Server is reachable. |
| `QuotesApi/Extensions/HealthEndpointExtensions.cs` (new) | `GET /health`, anonymous | Health (200, or 503 when the database is down) plus identity (name, version, environment, OS, container ID): proof that it is the real app in the container. |
| `QuotesApi/Program.cs` | `AddApiHealthChecks()` + `MapHealthEndpoint()` | Registers the endpoint. |
| `compose.yaml` (new) | SQL Server 2022 + the `quotes-api:0.1.0` image | The SQL Server for the container. It only runs images and builds nothing, so there is still no Dockerfile. |
| `.env.example` (new), `.gitignore` (new) | The secrets compose needs; `.env` is git-ignored | The SA password and JWT key never go in a committed file. |
| `global.json` (new) | Pins SDK 10.0.100+ | This machine also has SDK 11 preview, which `dotnet` would pick otherwise. |
| `QuotesApi/.gitignore` (new) | bin/obj | As in the other pieces. |
| `.github/workflows/day-5-2.yml` (new), root `README.md` | CI: publish the image, start compose, check `/health` and the API | Proves on every push that the image builds and runs. |

### Two departures from the task text, both found by running it

1. **`ContainerRepository` instead of `ContainerImageName`.** `ContainerImageName` still works, but the SDK warns: *CONTAINER003: The property 'ContainerImageName' was set but is obsolete - please use 'ContainerRepository' instead.* The result is the same image name.
2. **`10.0-alpine-extra` instead of `10.0-alpine`.** With plain alpine, the image built, but the app crashed at its first database query:

   ```
   Unhandled exception. System.NotSupportedException: Globalization Invariant Mode is not supported.
      at Microsoft.EntityFrameworkCore.Storage.RelationalConnection.OpenInternalAsync(...)
   ```

   Plain alpine has no ICU (culture data), so .NET runs in globalization-invariant mode, and `Microsoft.Data.SqlClient` refuses to connect in that mode. `alpine-extra` is the same Alpine image plus ICU and time-zone data. It is still Alpine and still smaller than the Debian default:

   | Base image | `docker images` size |
   |---|---:|
   | `aspnet:10.0` (Debian, the SDK default) | 430 MB |
   | `aspnet:10.0-alpine-extra` (used) | **322 MB** (−25 %) |

## What the SDK does for you (instead of a Dockerfile)

| Dockerfile line you'd normally write | What `/t:PublishContainer` does |
|---|---|
| `FROM mcr.microsoft.com/dotnet/sdk` + `RUN dotnet publish` (build stage) | Publishes on your machine, the normal `dotnet publish` |
| `FROM mcr.microsoft.com/dotnet/aspnet` | `ContainerBaseImage` |
| `COPY --from=build /app .` | Adds the publish output as a layer in `/app` |
| `USER app` | Runs as the non-root `app` user (uid 1654) by default |
| `EXPOSE 8080` | The base image sets `ASPNETCORE_HTTP_PORTS=8080`, and the SDK exposes it |
| `ENTRYPOINT ["dotnet", "QuotesApi.dll"]` | Sets `dotnet /app/QuotesApi.dll` |
| `docker build -t quotes-api:0.1.0` | `ContainerRepository` + `ContainerImageTag`, loaded into the local Docker daemon |

It doesn't need Docker to *build* the image: the SDK writes the image layers itself. Docker is only the destination it loads the image into.

## Connecting to SQL Server

Inside the container, `appsettings.json`'s connection string can't work. `localhost\SQLEXPRESS` is the container itself, not your PC, and `Trusted_Connection` is a Windows login, which a Linux container doesn't have. So in the container the connection string comes from an **environment variable** (`ConnectionStrings__Quotes`, which overrides `ConnectionStrings:Quotes`) and uses a SQL login.

### Option A (used): SQL Server 2022 in a container, with `compose.yaml`

- `sqlserver` runs `mcr.microsoft.com/mssql/server:2022-latest` with a volume, so data survives `docker compose down`.
- Its healthcheck runs `sqlcmd SELECT 1`. `api` waits until SQL Server is healthy, because it runs EF Core migrations at startup and stops if the database is unreachable.
- `api` connects to `Server=sqlserver,1433`. Docker's network DNS resolves the service name to the SQL container.
- SQL Server is also published on host port **14333** (not 1433, so it can't clash with a local SQL Server). Connect SSMS or Azure Data Studio to `localhost,14333` with user `sa`.

### Option B: your Windows SQL Server Express (`localhost\SQLEXPRESS`)

This is possible, but needs changes on the SQL Server side:
1. In SQL Server Configuration Manager, enable **TCP/IP** for SQLEXPRESS and give it a fixed port, e.g. 1433. Containers can't use named-instance lookup.
2. Turn on **SQL Server and Windows Authentication mode**, create a SQL login with rights on a `QuotesApi` database, and restart the service.
3. Allow the port through Windows Firewall.
4. Use `Server=host.docker.internal,1433;Database=QuotesApi;User Id=<login>;Password=<password>;TrustServerCertificate=True` as `ConnectionStrings__Quotes`.

Option A needs none of that and is identical on every machine and in CI.

## Run it

```powershell
# 0. Docker Desktop running

# 1. Build the image
cd day-5/piece-2/QuotesApi
dotnet publish --os linux --arch x64 /t:PublishContainer
docker images quotes-api            # quotes-api   0.1.0

# 2. Secrets for compose (once): copy the template and fill in both values
cd ..
Copy-Item .env.example .env
notepad .env
#   MSSQL_SA_PASSWORD = 8+ chars with upper, lower, digit and symbol
#   JWT_SIGNING_KEY   = $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)

# 3. Start SQL Server + the API
docker compose up -d
docker compose ps                   # sqlserver (healthy), api (running)

# 4. Hit it
Invoke-RestMethod http://localhost:8080/health
```

Open http://localhost:8080/swagger for the full API. To stop: `docker compose down`, or `docker compose down -v` to also delete the database.

### Plain `docker run`, as in the task

The task's `docker run -p 8080:8080 quotes-api:0.1.0` starts the image, but with no settings the app stops at startup: it looks for `localhost\SQLEXPRESS` inside the container. The image is fine; it needs its configuration. With SQL Server from compose already running:

```powershell
docker run --rm -p 8080:8080 --network quotes-day5_default `
  -e "ConnectionStrings__Quotes=Server=sqlserver,1433;Database=QuotesApi;User Id=sa;Password=<sa password>;TrustServerCertificate=True" `
  -e "Jwt__SigningKey=<base64 key>" `
  quotes-api:0.1.0
```

(Stop the compose `api` first, `docker compose stop api`, or use `-p 8081:8080`.)

## Proof it's the real app (results from this machine)

**`GET http://localhost:8080/health`**: 200

```json
{"status":"Healthy","service":"QuotesApi","version":"0.1.0","environment":"Production",
 "os":"Alpine Linux v3.24","host":"9355d4bbfc29",
 "checks":{"database":{"status":"Healthy","durationMs":135.6,"error":null}}}
```

- `os` is **Alpine Linux**: it runs in the container, not on Windows.
- `host` is the **container ID** (`docker ps` shows the same).
- `version` **0.1.0** matches the image tag.
- `database` **Healthy** means it reached SQL Server.

**The full API, through the container** (with `ASPNETCORE_ENVIRONMENT=Development` and a seed user, see `.env.example`):

| Call | Result |
|---|---|
| `POST /api/auth/login` | 200, JWT issued |
| `GET /api/auth/me` with the token | `ownerId: "local:1"`, `scopes: ["quotes.write"]` |
| `GET /api/auth/me` without a token | 401 |
| `POST /api/quotes` | 201, `{"id":1,"author":".NET 10 SDK","text":"Shipped without a Dockerfile."}` |
| `GET /api/quotes` | the quote is listed |
| `GET /swagger/v1/swagger.json` | 200 |
| `sqlcmd` in the SQL container | tables `__EFMigrationsHistory`, `Quotes`, `RefreshTokens`, `Users`, and the quote row |

**Database stopped** (`docker compose stop sqlserver`): `/health` returns **503** `{"status":"Unhealthy", ... "database":{"status":"Unhealthy"}}`. The endpoint really checks the database.

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| `NETSDK1047: Assets file ... doesn't have a target for 'net10.0/linux-x64'` | Seen right after editing the `.csproj`: an IDE restore overwrote the assets without the Linux target. Run the publish command again, or run `dotnet restore -r linux-x64` first. |
| `Globalization Invariant Mode is not supported` | Plain `-alpine` base image; use `-alpine-extra` (see above). |
| `api` exits right away, SQL error 26 "Error Locating Server/Instance" | No `ConnectionStrings__Quotes`: it is using `localhost\SQLEXPRESS` from appsettings.json. |
| `api` exits with a `Jwt` options validation error | No `Jwt__SigningKey`, or it isn't Base64 of 32+ bytes. |
| `sqlserver` never gets healthy | `MSSQL_SA_PASSWORD` too weak: SQL Server refuses to start. See `docker compose logs sqlserver`. |
| Port 8080 already in use | Change `"8080:8080"` to `"8081:8080"` in `compose.yaml`. |
