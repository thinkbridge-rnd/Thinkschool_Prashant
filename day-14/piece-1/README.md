# Day 14 · Piece 1: Reactive forms + accessibility (create a quote)

A **create-a-quote** form added to the Day 13 Quotes Dashboard. It uses Angular Reactive Forms and posts to my real Week-1 API with `POST /api/quotes`. It has validators that match the backend and full a11y wiring. Submission write-up: [SUBMISSION.md](SUBMISSION.md).

## Screenshots (live against the Week-1 API on :5235)

**1. Filled form, before submit.** The counters count trimmed characters (3 of 200, 36 of 1000).

![Filled form before submit](<quotes-dashboard/src/app/Images/piece1-1-filled.png>)

**2. Success.** "Quote #14 by Sai was added." The form is reset, #14 shows in the detail and is highlighted on page 2 of 2 (the page the new quote lands on). This was taken before the label fix: the detail still says "Fetched from GET /api/quotes/14"; it now says "Just created: returned by POST /api/quotes (201)".

![Success: quote #14 added](<quotes-dashboard/src/app/Images/piece1-2-success.png>)

**3. List after creating.** "9 total". The new quotes #12 and #13 are on page 2, and #13 is open in the detail.

![List after creating quotes](<quotes-dashboard/src/app/Images/piece1-3-list-after-create.png>)

**4. Invalid state.** Pressing Add quote with both fields empty shows "Author is required." and "Quote text is required." with red borders, and sends no request.

![Invalid submit: both required errors shown](<quotes-dashboard/src/app/Images/piece1-4-invalid-submit.png>)

## The real contract (`day-5/piece-6/QuotesApi`)

| | |
|---|---|
| Request | `{ author, text }` (`CreateQuoteRequest`) |
| Rules | Both are **trimmed**, then required; `author` ≤ 200, `text` ≤ 1000 (`Domain/Quote.cs`) |
| 201 | `{ id, author, text }` + `Location: /api/quotes/{id}` |
| 400 | ValidationProblem `errors.author / errors.text / errors.owner` |
| 401 / 403 | Needs a bearer token with the **`quotes.write`** scope (`Policies.CanEditQuotes`) |

## Files changed (starting from a copy of `day-13/piece-2/quotes-dashboard`)

| File | Change |
|---|---|
| `src/app/create-quote/create-quote.component.{ts,html,css,spec.ts}` | **New**: the form, its template and styles, and 19 tests (including axe) |
| `src/app/models/quote.model.ts` | `CreateQuoteRequest`, `AUTHOR_MAX_LENGTH`, `TEXT_MAX_LENGTH` |
| `src/app/services/quote.service.ts` | `createQuote()` |
| `src/app/quotes/quotes.component.{ts,html,css,spec.ts}` | Hosts `<app-create-quote>`; `onQuoteCreated()` shows the new quote and reloads its list page; 2 tests |
| `proxy.auto.mjs` | Attaches `Authorization: Bearer $QUOTES_API_TOKEN` when that variable is set |
| `package.json` | `axe-core` dev dependency (tests only) |

## How to run

```powershell
# 1) Week-1 API (terminal 1)
cd D:\thinkSchool\day-5\piece-6\QuotesApi
dotnet run --launch-profile http          # "Now listening on: http://localhost:5235"

# 2) Get a token (terminal 2): the seed user from your user-secrets (SeedUser:Email / SeedUser:Password)
$r = Invoke-RestMethod -Method Post http://localhost:5235/api/auth/login `
       -ContentType application/json -Body '{"email":"<seed email>","password":"<seed password>"}'
$env:QUOTES_API_TOKEN = $r.access_token

# 3) Angular app (same terminal 2)
cd D:\thinkSchool\day-14\piece-1\quotes-dashboard
npm install                                # first time only
npm start                                  # prints "[proxy] QUOTES_API_TOKEN set…"
# open http://localhost:4200

# Tests / build: run from PowerShell with an upper-case D:\ path.
# From Git Bash (d:/…) Vitest fails with "failed to find the runner".
npx ng test --watch=false                  # 39 tests
npx ng build
```

Without step 2 the app still reads quotes, and a valid submit shows the API's **401** in the form's error region. That is a quick way to check the server-error state. The token expires after 30 min in Development: log in again and restart `npm start`.

## Commit and PR (manual)

```powershell
cd D:\thinkSchool
git checkout -b day-14-piece-1-reactive-forms-a11y
git add day-14/piece-1                     # node_modules, dist, .angular are git-ignored
git commit -m "Day 14 piece 1: reactive create-quote form with a11y"
git push -u origin day-14-piece-1-reactive-forms-a11y
gh pr create --base main --title "Day 14 piece 1: Reactive create-quote form + accessibility" --body "Create-a-quote form against POST /api/quotes: trim-aware validators matching Domain/Quote.cs, aria-invalid/aria-describedby, focus to first invalid field, live regions, 401/403/400/500 handling. See day-14/piece-1/SUBMISSION.md."
```
