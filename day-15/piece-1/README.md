# Day 15 · Piece 1: HttpClient + interceptors, login and sign out

The quotes dashboard signs in to the Week-1 API (`day-5/piece-6/QuotesApi`) and talks to it through functional interceptors. Full write-up: [SUBMISSION.md](SUBMISSION.md).

| Where | What |
|---|---|
| `contract-tests/` | Tests that pin the real API's answers; they record `quotes-dashboard/src/testing/contract/*.json` |
| `quotes-dashboard/src/app/http/` | Interceptors (auth header, GET retry with backoff, errors) and the typed `AppError` |
| `quotes-dashboard/src/app/auth/` | Login page, session, sign out, route guards |

## Run

```powershell
# 1) API (terminal 1)
cd D:\thinkSchool\day-5\piece-6\QuotesApi
dotnet run --launch-profile http             # http://localhost:5235

# 2) App (terminal 2), after the API is up
cd D:\thinkSchool\day-15\piece-1\quotes-dashboard
npm install                                  # first time only
npm start                                    # http://localhost:4200
```

Sign in with the API's seed user: `SeedUser:Email` and `SeedUser:Password` from `dotnet user-secrets list` in the API folder. `QUOTES_API_TOKEN` from day 14 is no longer used.

If `KeyVault:Uri` is in your user secrets, the API contacts Azure Key Vault when it starts. To stay local, run `dotnet run --launch-profile http -- --KeyVault:Uri=` instead.

## Test

```powershell
cd D:\thinkSchool\day-15\piece-1
dotnet test contract-tests                   # 14 tests; needs SQL Server Express (or set CONTRACT_SQLSERVER)

cd quotes-dashboard
npx ng test --watch=false                    # 74 tests
npx ng build
```

After a deliberate API change, record the contract again with `$env:RECORD_CONTRACT = '1'`, run the contract tests, then remove the variable.
