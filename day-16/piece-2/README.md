# Day 16 · Piece 2: State management, signals first

The Quotes Dashboard keeps its list state in one signal-based service, `QuotesStore`. It loads, creates and deletes quotes through the existing `QuoteService`, against the real Week-1 ASP.NET Core API. There is no NgRx.

The brief, the full store and the rule for adopting NgRx are in [SUBMISSION.md](SUBMISSION.md).

## Run it

You need Node.js, the .NET 10 SDK and SQL Server Express.

**Terminal 1: the Week-1 API**

```powershell
cd D:\thinkSchool\day-5\piece-6\QuotesApi
dotnet run --launch-profile http -- --KeyVault:Uri=      # http://localhost:5235, without Azure Key Vault
```

Sign in with the `SeedUser:Email` and `SeedUser:Password` from that project's user secrets. This API has no register endpoint.

**Terminal 2: the app, once the API is up**

```powershell
cd D:\thinkSchool\day-16\piece-2\quotes-dashboard
npm install                                              # first time only
npm start                                                # http://localhost:4200
```

The proxy uses the first API it finds, in this order: 5235, 5159, 5158. To use the Day-11 data on 5159 while 5235 is also running, run `$env:QUOTES_API_PORT = '5159'` before `npm start`.

## The API

| Request | Success | Other answers |
|---|---|---|
| `GET /api/quotes?page=1&size=20` | 200 `{ page, size, totalCount, totalPages, items }` | 400 for an invalid page or size |
| `GET /api/quotes/{id}` | 200 `{ id, author, text }` | 404 |
| `POST /api/quotes` `{ author, text }` | 201 with the new quote | 400 with messages per field, 401 |
| `DELETE /api/quotes/{id}` | 204, no body | 401 no token, 403 not your quote, 404 already gone |

## Concepts

**State** is what the app must remember: the quotes, the page, whether a request is running, what went wrong. Without a store it sits in the component and is lost when you open another page.

**`signal()`** holds a value. When it changes, only what reads it updates.

**`computed()`** is a value worked out from other signals. `hasQuotes` is never set by hand, so it can't be out of date.

**Store**: a service that owns the state. Components read its signals and call its methods. The writable signals are private, so every change goes through a method.

```
template ──click──► QuotesStore.delete(5) ──► QuoteService.deleteQuote(5) ──► DELETE /api/quotes/5
   ▲                      │                                                        │
   └── signals update ◄───┴──────────────── 204 / 403 / 404 ◄──────────────────────┘
```

| Layer | Job |
|---|---|
| `QuotesComponent` | Shows signals and passes on clicks. Keeps only screen state, such as the search text. |
| `QuotesStore` | Holds the state and decides what each answer means |
| `QuoteService` | The only place that calls the quotes API, and checks the shape of each answer |

### The signals

| Signal | Stores |
|---|---|
| `list` | `idle`, `loading`, `error` with a message, or `loaded` with the page |
| `page` | Current page number |
| `deletingIds` (private) | Quotes with a DELETE under way |
| `deletedIds` (private) | Quotes already deleted, removed from every later answer |
| `deleteError` | Why the last delete failed, or null |
| `counted` (private) | Total for the Day-11 APIs, whose list has no `totalCount` |

| Computed | Works out |
|---|---|
| `loading`, `error`, `data` | Parts of `list` |
| `quotes` | The page without deleted quotes; page 1 also has the quotes you added on top |
| `hasQuotes`, `isEmpty` | Whether there is something to show |
| `totalCount`, `totalPages`, `canGoBack`, `canGoForward` | Paging |

### Loading, error and empty

These are one value, not three separate flags, so "loading" and "error" can't both be true. `isEmpty` is true only after the API answered with nothing: not while loading, and not after a failure.

A refresh after a create or delete runs in the background, so the list doesn't flash back to skeletons.

### Concurrent requests

| Situation | What the store does |
|---|---|
| A slow page 1 answers after page 2 | `loadPage` cancels the previous request, so page 1 never arrives |
| A list read before a delete still has the quote | `deletedIds` filters it out |
| Two deletes at once | Each id is tracked separately |
| Double click on Delete | The second click is ignored |
| Someone else deleted the quote first (404) | The quote is removed, with no error |
| Page changed while a delete runs | You stay on the new page |

A delete is **not optimistic**: the quote stays until the API confirms, because only the API knows whether you own it.

## Automatic tests

```powershell
cd D:\thinkSchool\day-16\piece-2\quotes-dashboard     # capital D:
npx ng test --watch=false
npx ng build
```

Expected: 8 files, 113 tests passed. `quotes.store.spec.ts` tests the store without any component.

## Manual tests

| Do this | Expect |
|---|---|
| Add a quote | It appears on top, "Added by you", and the total goes up |
| Press Delete, then Cancel | A pop-up asks "Are you sure you want to delete this quote?". Cancel or Esc keeps the quote |
| Press Delete, then "Yes, delete" | "Deleting…", then the card goes and the total goes down |
| Delete a quote you did not add | It stays: "you can only delete quotes you added" |
| Go to page 2, open a quote, press Back | You are still on page 2 |
| DevTools > Network > Slow 3G, press Refresh | Grey placeholder cards |
| Stop the API, press Refresh | "Couldn't load quotes" and "Offline". Start the API, press Try again: the list returns |
| Search for a quote number, then delete it | "No quote #…" |

## Verification log

Run on 24 December 2026 by the coding agent: production build in headless Chrome, Week-1 API, and a new SQL Server database that was dropped afterwards. Slow answers were made by holding real responses back in the browser.

| State or edge | Result |
|---|---|
| Empty | New database: "No quotes yet", 0 quotes |
| Create | `POST /api/quotes`, then `GET /api/quotes?page=1&size=20`; 1 quote |
| Loading | Placeholder cards, Refresh disabled |
| Success | 41 quotes on 3 pages |
| Slow page 1, then page 2 | Page 1's request cancelled, page 2 stayed |
| Delete the only quote on page 3 | Went to page 2 of 2, 40 quotes |
| Delete someone else's quote | 403, card stayed, reason shown |
| Delete a quote that is already gone | 404, card removed, no error |
| Two deletes at once, plus a double click | #6 finished while #5 still said "Deleting…"; one DELETE sent for #5 |
| API stopped during a delete | Card stayed: "may not have been deleted" |
| API stopped, then Refresh | "Offline" and the error message |
| API started again, then Try again | List returned, 36 quotes |

All 17 browser checks passed, with no console errors. 113 of 113 unit tests passed and the production build succeeded.

## One bug, caught and fixed

**Wrong assumption:** the store owns the list, so removing a quote from the store removes it from the screen.

A search by quote number shows an answer from `GET /api/quotes/{id}`, which is not part of the list. After deleting a quote found that way, its card stayed on screen. The new test failed with `expected 1 to be +0` cards.

**Fix:** the store has `isDeleted(id)`, and the search result and the "View quote" link check it. The test now passes, and so does the same check in the browser.

## What breaks if the API changes

| Change in the Week-1 API | Effect |
|---|---|
| `items` or `totalCount` renamed | The list shows an error naming the expected shape, not an empty list |
| `id`, `author` or `text` renamed | The list shows an error naming the missing field |
| `page` or `size` renamed in the query | No error: the API uses its defaults, so Next can keep showing the first page |
| `totalPages` renamed or removed | Nothing: pages are worked out from `totalCount` |
| DELETE answers 404 for someone else's quote, not 403 | The card disappears although the quote still exists, and it stays hidden until the page is reloaded |
| List sorted newest first | Works, but the quotes you add still go on top of page 1 |

## Known limits

- The store is in memory in one browser tab. Another tab or user's change appears only after a refresh.
- If a background refresh fails, the error replaces the list that was showing.
- Every quote has a Delete button, because the Week-1 API doesn't send the owner. The 403 decides.
- Searching by name covers only the current page.
- The Day-11 APIs have stricter limits (author 2–100, text 5–500 characters). The form then shows the API's own message.
