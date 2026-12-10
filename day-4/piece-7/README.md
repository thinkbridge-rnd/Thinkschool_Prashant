# Day 4 · Piece 7 — Configuration done right

Before this piece, configuration was read by hand: `JwtOptions.LoadAndValidate(configuration)` returned a plain object, registered as a singleton and injected everywhere. Settings were fixed at startup, Key Vault silently overrode environment variables, and nothing stopped a secret from being committed in `appsettings.json`.

This piece moves every setting to the **options pattern**:

- Each configuration section has a typed record.
- Each record is bound with `services.AddOptions<T>().Bind(...)` and validated at startup.
- Each consumer injects `IOptions<T>`, `IOptionsSnapshot<T>` or `IOptionsMonitor<T>`, depending on how long it lives.

The code starts from Day 4 Piece 6 (same API, same App Insights setup).

## What changed and why

| File | Change | Why |
|---|---|---|
| `Auth/JwtOptions.cs` | Now a `record`. `AccessTokenMinutes` (int) → `AccessTokenLifetime` (TimeSpan); `RefreshTokenDays` → `RefreshTokenLifetime`. `LoadAndValidate` → `JwtOptionsValidator : IValidateOptions<JwtOptions>`. | A typed record as in the task. TimeSpan says its unit in the value (`"00:15:00"`), not in the name. The validator reports **all** problems at once and also runs on every reload. |
| `Auth/EntraIdOptions.cs` | `record` + `EntraIdOptionsValidator` (valid when not configured). | Same pattern for every section. |
| `Auth/SeedUserOptions.cs` (new) | Typed `SeedUser` section. | It was the last section read with string keys (`Configuration["SeedUser:Email"]`). |
| `Infrastructure/KeyVaultOptions.cs` (new) | Typed `KeyVault` section, read with `Get<KeyVaultOptions>()`. | Typed too, but it can't use `IOptions`: it is needed while configuration is still being built, before the container exists. |
| `Auth/AuthenticationExtensions.cs` | `AddOptions<T>().Bind(section).ValidateOnStart()` for Jwt and EntraId. The JWT bearer schemes get their settings through `AddOptions<JwtBearerOptions>(scheme).Configure<IOptions<JwtOptions>>(...)`. | The options pattern end to end. `ValidateOnStart` keeps fail-fast at startup. |
| `Auth/JwtTokenService.cs` | Singleton → **`IOptionsMonitor<JwtOptions>`** + `OnChange`. | See "Which interface where". |
| `Auth/RefreshTokenService.cs` | Scoped → **`IOptionsSnapshot<JwtOptions>`**. | See "Which interface where". |
| `Auth/CallerIdentity.cs`, `/api/auth/me` | **`IOptions<JwtOptions>`**. | They only need the issuer, which is fixed at startup. |
| `Infrastructure/LastKnownGoodOptionsFactory.cs` (new) | Keeps the last valid options when a reload fails validation. | Found by testing; see "Found while testing". |
| `Infrastructure/ConfigurationSecretsGuard.cs` (new) | Stops the app at startup if a secret is in any `appsettings*.json`. | Enforces "secrets never go in appsettings.json" instead of hoping for it. |
| `Program.cs` | Environment variables and command line are re-added after Key Vault. Calls the guard. `SeedUser` via `IOptions`. | Restores the precedence order the task requires (see below). |
| `appsettings.json` | `"AccessTokenLifetime": "00:15:00"`, `"RefreshTokenLifetime": "7.00:00:00"`. | New setting names and types. |
| `appsettings.Development.json` | `"Jwt": { "AccessTokenLifetime": "01:00:00" }`. | One-hour tokens while developing. It also shows the environment layer overriding the default. |
| `global.json` | Pins the .NET 10 SDK. | As in earlier pieces. |

**Renamed settings:** if you set `Jwt:AccessTokenMinutes` or `Jwt:RefreshTokenDays` anywhere (environment variables, App Service settings), rename them:

| Old | New |
|---|---|
| `Jwt__AccessTokenMinutes=15` | `Jwt__AccessTokenLifetime=00:15:00` |
| `Jwt__RefreshTokenDays=7` | `Jwt__RefreshTokenLifetime=7.00:00:00` |

## Where configuration comes from (lowest → highest)

| # | Source | What goes there | Secrets? |
|---|---|---|---|
| 1 | `appsettings.json` | Defaults (issuer, audience, lifetimes, log levels) | ❌ never |
| 2 | `appsettings.{Environment}.json` | Per-environment overrides (`Development`: 1-hour tokens, SQL logging) | ❌ never |
| 3 | User secrets (Development only) | Local secrets: `Jwt:SigningKey`, `SeedUser:*`, `KeyVault:Uri` | ✅ local only, outside the repo |
| 4 | Azure Key Vault (if `KeyVault:Uri` is set) | `AzureMonitor--ConnectionString` | ✅ |
| 5 | **Environment variables** | Production settings, Key Vault references | ✅ as Key Vault references |
| 6 | Command-line arguments | One-off overrides (`--urls`) | |

A later source wins. `Jwt__AccessTokenLifetime` (environment variable, `__` = `:`) beats both JSON files.

**The precedence fix:** `AddAzureKeyVault()` adds Key Vault as the *last* source, which put it **above** environment variables. An environment variable could then never override a vault secret, contrary to the rule. `Program.cs` now adds environment variables and command-line arguments again after Key Vault, so they're back on top.

## Which interface where

| Interface | Lifetime | When it reads | Used by | Why |
|---|---|---|---|---|
| `IOptions<T>` | singleton | once, at first use | `CallerIdentity`, `/me`, JWT bearer validation, seeding | They need only the **issuer**, which must stay fixed: the validator reads it once. |
| `IOptionsSnapshot<T>` | scoped | once **per request** | `RefreshTokenService` (scoped) | A changed `RefreshTokenLifetime` applies from the next request, and within a request issue and rotate always see the same value. |
| `IOptionsMonitor<T>` | singleton | `CurrentValue` at any time + `OnChange` | `JwtTokenService` (singleton) | A singleton can't take a snapshot (scoped), and `IOptions` would freeze the values. The monitor gives live `AccessTokenLifetime` and `AdminEmails`, plus a notification on change. |

**What reloads live and what needs a restart:**
- `AccessTokenLifetime`, `RefreshTokenLifetime` and `AdminEmails` apply to the next login or refresh.
- `Issuer`, `Audience` and `SigningKey` need a restart. The JWT bearer handler builds its validation parameters once. If `JwtTokenService` signed with a new key at runtime, the API would reject its own tokens. So the service keeps the startup values for these three, and `OnChange` logs a **"restart required"** warning when one of them changes (without ever logging the key).

## Secrets

- **Never in `appsettings*.json`.** `ConfigurationSecretsGuard` checks every appsettings file at startup for:
  - `Jwt:SigningKey`, `SeedUser:Password` and `AzureMonitor:ConnectionString`;
  - any `ConnectionStrings:*` value containing `Password=` or `Pwd=`.

  If it finds one, the app doesn't start, and the error names each key and file. A secret in the file is caught even when another source overrides it.
- **Local development: user secrets**
  ```powershell
  dotnet user-secrets set "Jwt:SigningKey" "<base64 of 32 random bytes>"
  dotnet user-secrets set "SeedUser:Email" "dev@quotes.local"
  dotnet user-secrets set "SeedUser:Password" "<password>"
  ```
- **Production: Key Vault references in environment variables.** In App Service or Container Apps, set an app setting (which becomes an environment variable) whose value is a reference, not the secret:
  ```
  Jwt__SigningKey                 = @Microsoft.KeyVault(VaultName=key-vault-pg;SecretName=Jwt--SigningKey)
  AzureMonitor__ConnectionString  = @Microsoft.KeyVault(VaultName=key-vault-pg;SecretName=AzureMonitor--ConnectionString)
  ```
  The platform resolves the reference with the app's managed identity, which needs the **Key Vault Secrets User** role. The app just sees `Jwt:SigningKey`; no code is involved. The in-code Key Vault provider (`KeyVault:Uri`) stays for local development against the real vault.

## Found while testing: one typo could break every login

With validation on, .NET re-validates options on every reload. When I saved `"AccessTokenLifetime": "00:00:10"` (below the 1-minute minimum) while the app was running, **every login and refresh returned 500** until the file was fixed. The monitor and the snapshot both throw on every read.

`LastKnownGoodOptionsFactory<JwtOptions>` replaces the default options factory:
- **At startup** there's no previous value, so invalid settings still stop the app (`ValidateOnStart`).
- **After a bad reload** it logs one error with the reason and keeps serving the last valid settings. Once the file is fixed, it logs "valid again" and switches to the new values.

`IOptions`, `IOptionsSnapshot` and `IOptionsMonitor` all build their values through the factory, so one class covers all three.

## How it was verified

The API was run on port 5299, with `--KeyVault:Uri=` on the command line so test traffic stayed out of App Insights. Login was done with the dev seed user.

| # | Scenario | Result |
|---|---|---|
| 1 | Development: `appsettings.Development.json` (01:00:00) over `appsettings.json` (00:15:00) | `expires_in = 3600` ✅, refresh 200 ✅ |
| 2 | Edited the Development file to `00:30:00` while running | next login `1800`, no restart ✅; `OnChange` logged the reload ✅ |
| 3 | Edited it to an invalid `00:00:10` while running | login still `1800`, refresh 200 ✅; one error logged ✅ (before the fix: 500) |
| 4 | Fixed the file | `3600` ✅; "valid again" logged ✅ |
| 5 | Environment variable `Jwt__AccessTokenLifetime=00:05:00` | `expires_in = 300`: beats both JSON files ✅ |
| 6 | Invalid at startup (`Jwt__AccessTokenLifetime=00:00:10`) | app refuses to start: `OptionsValidationException: Jwt:AccessTokenLifetime must be between …` ✅ |
| 7 | Signing key and a password connection string put in `appsettings.Development.json` | app refuses to start, naming both keys and the file ✅ |
| 8 | Key Vault **on** + environment variable `AzureMonitor__ConnectionString` (fake, pointing to a local capture server) | telemetry went to the capture server with the fake key: the environment variable won over Key Vault ✅ |
| — | `--KeyVault:Uri=` on the command line | overrode the vault URI in user secrets (App Insights off) ✅ |

## Try it yourself

```powershell
cd day-4/piece-7/QuotesApi
dotnet run --launch-profile http
```

1. Log in from Postman: `expires_in` is **3600** (Development override).
2. While it runs, change `AccessTokenLifetime` in `appsettings.Development.json` to `"00:30:00"` and save. The console prints `Jwt settings reloaded: access tokens now last 00:30:00`, and the next login returns **1800**.
3. Save an invalid value (`"00:00:10"`). The console logs an error, and login still works with 1800.
4. Stop the app and run `$env:Jwt__AccessTokenLifetime = "00:05:00"; dotnet run --launch-profile http`. Login returns **300**: the environment variable wins. Clear it with `Remove-Item Env:Jwt__AccessTokenLifetime`.
