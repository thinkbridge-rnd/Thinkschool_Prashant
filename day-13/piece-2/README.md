# Day 13 · Piece 2: A real component from a spec (Quotes list + detail)

> Paste-ready exercise answer (brief + agent output + verification log): **[SUBMISSION.md](SUBMISSION.md)**

## The task

Direct an agent to build a **quotes list + detail component** against the real Week-1 API, then stand behind what it ships:

- **signals** for loading / error / data
- **`inject()`** for the service
- the **model typed** (no `any`)
- real endpoints and fields named in the brief
- verify **loading / error / empty** and the **stale-response race** (list and detail can interleave)
- catch at least one thing the agent got wrong and make it fix it

## What this builds

A two-pane page in `quotes-dashboard/` (Angular 21, standalone, zoneless):

| Pane | API call | Shows |
|---|---|---|
| **List** (left) | `GET /api/quotes?page={n}&size=5` | 5 quotes per page, total count, Previous / Next, search on the page |
| **Detail** (right) | `GET /api/quotes/{id}` | The selected quote, fetched on its own; "Open quote #" box; not-found / error / retry |

## Screenshots (live against the Week-1 API on :5235)

| List + detail | Page 2 (detail stays open) |
|---|---|
| ![List and detail](quotes-dashboard/src/app/Images/piece2-2-detail.png) | ![Page 2](quotes-dashboard/src/app/Images/piece2-3-page2.png) |
| **Quote #1 → 404 (soft-deleted)** | **API stopped** |
| ![Not found](quotes-dashboard/src/app/Images/piece2-4-not-found.png) | ![API down](quotes-dashboard/src/app/Images/piece2-5-api-down.png) |

## The real API contract (`day-5/piece-6/QuotesApi`)

| Request | Response |
|---|---|
| `GET /api/quotes?page=1&size=5` | `200 {"page":1,"size":5,"totalCount":7,"totalPages":2,"items":[{"id":2,"author":"Seneca","text":"Begin at once to live."}, …]}` |
| `GET /api/quotes/5` | `200 {"id":5,"author":"A. P. J. Abdul Kalam","text":"Dream, dream, dream. …"}` |
| `GET /api/quotes/1` | `404`, **empty body** (row is soft-deleted) |
| `GET /api/quotes/0` | `400 application/problem+json {"errors":{"id":["ID must be greater than zero."]}}` |
| `GET /api/quotes/abc` | `401` (doesn't match `{id:int}`, falls to the fallback auth policy) |

C# contracts: `QuoteResponse(int Id, string Author, string Text)` and `PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items)`.

## Files changed in piece-2 (starting from the piece-1 copy)

| File | What changed | Why |
|---|---|---|
| [models/quote.model.ts](quotes-dashboard/src/app/models/quote.model.ts) | `QuotesPage` now carries `page`, `size`, `totalPages`. New `RemoteData<T>` union: `idle \| loading \| error \| loaded` | One signal per request holds loading/error/data, so the screen can't show data next to an error |
| [services/quote.service.ts](quotes-dashboard/src/app/services/quote.service.ts) | Added `getQuote(id)` → `GET /api/quotes/{id}`. `toQuote()` is exported and reused for the detail. `isRecord()` type guard | The detail endpoint, checked at runtime like the list (no `any`) |
| [quotes/quotes.component.ts](quotes-dashboard/src/app/quotes/quotes.component.ts) | Rewritten as list + detail: `list` / `detail` / `page` / `selectedId` / `searchTerm` signals; `computed` for quotes, paging and errors; `effect` sets the tab title; cancel-and-guard against races; `describeError` returns `notFound` | The task: signals for loading/error/data, races, a real 404 |
| [quotes/quotes.component.html](quotes-dashboard/src/app/quotes/quotes.component.html) | Two panes, pager, "Open quote #" box, `@switch` per request status | List + detail UI |
| [quotes/quotes.component.css](quotes-dashboard/src/app/quotes/quotes.component.css) | Two-column layout (one column under 860px), selectable rows, detail card, pager | Look and feel |
| [quotes/quotes.component.spec.ts](quotes-dashboard/src/app/quotes/quotes.component.spec.ts) | 17 tests: loading/error/empty, paging, both races, interleave, 404, 400, retry, bad id, contract changes | Verification |
| `src/index.html` | Title "Quotes Dashboard" | The `effect()` resets the tab title to this |
| `src/app/Images/piece2-*.png` | Live screenshots | README / submission |

Unchanged from piece-1: `main.ts` (`bootstrapApplication`), `app.config.ts` (`provideHttpClient(withFetch())`, zoneless), `app.ts`, the proxy files and `package.json` scripts.

## Concepts used

| Concept | Where | What it does here |
|---|---|---|
| `signal()` | `list`, `detail`, `page`, `selectedId`, `searchTerm` | Writable source state. A `.set()` tells zoneless Angular to re-render |
| `RemoteData<T>` union in one signal | `list`, `detail` | Loading / error / data are mutually exclusive by type: no stale total next to an error |
| `computed()` | `quotes`, `filteredQuotes`, `canGoForward`, `pageLabel`, `detailQuote`, `detailError` | Derived, cached, recomputed only when its inputs change |
| `effect()` | constructor | Side effect only: syncs the browser tab title to the open quote |
| `inject()` | `QuoteService`, `HttpClient`, `Title`, `DestroyRef` | DI without constructor parameters |
| Cancel + guard (race fix) | `loadPage()`, `select()` | `unsubscribe()` cancels the old HTTP request, and the callback ignores an answer whose page or id is no longer current |
| Separate list/detail state | two signals | A list refresh can never overwrite the detail, and the detail can never overwrite the list |
| `unknown` + type guards | `toQuote`, `toQuotesPage`, `describeError` | No `any`: bodies and errors are narrowed before use |
| Control flow | template | `@switch (list().status)`, `@if (detailQuote(); as quote)`, `@for (… ; track quote.id)`, `@empty` |
| Zoneless | `app.config.ts` | No zone.js. Re-renders come from signal writes and template events |

## How to run

```powershell
# 1) Week-1 API (terminal 1)
cd D:\thinkSchool\day-5\piece-6\QuotesApi
dotnet run --launch-profile http          # wait for "Now listening on: http://localhost:5235"

# 2) Angular app (terminal 2)
cd D:\thinkSchool\day-13\piece-2\quotes-dashboard
npm install                                # first time only
npm start                                  # finds the API (prints "[proxy] /api -> http://localhost:5235")
# open http://localhost:4200

# Tests / build
npx ng test --watch=false                  # 18 tests
npx ng build
```

Start the API before `npm start`: the proxy picks the port once, at startup. To pin the Week-1 API, use `npm run start:week1`.
First-time setup (JWT signing key in user-secrets, SQL Express, Node/.NET install) is the same as piece-1: see [../piece-1/README.md](../piece-1/README.md#what-to-download-and-install).

**Things to try:** click a row (detail loads), click Next (the detail stays), type `1` in "Quote #" (not found), type `abc` (rejected, no request), stop the API and press Refresh (error, then Try again).

## Commit and PR (manual)

```powershell
cd D:\thinkSchool
git checkout -b day-13-piece-2-list-detail-component
git add day-13/piece-2                     # node_modules, dist, .angular are git-ignored
git commit -m "Day 13 piece 2: quotes list + detail component with signals"
git push -u origin day-13-piece-2-list-detail-component
gh pr create --base main --title "Day 13 piece 2: Quotes list + detail component" --body "List + detail against the Week-1 API: signals for loading/error/data, inject(), typed model, race handling. See day-13/piece-2/SUBMISSION.md."
```
