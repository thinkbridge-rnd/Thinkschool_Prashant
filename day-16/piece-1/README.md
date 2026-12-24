# Day 16 · Piece 1: Routing, lazy loading, guards and View Transitions

An Angular 21 quotes dashboard running against a real ASP.NET Core API. You sign in, browse all quotes page by page, search, add a quote, and open any quote on its own page at `/quotes/:id`.

That page is **lazy-loaded**, protected by a **functional guard**, reads its quote from a **route parameter**, and is joined to the list by a **View Transition**.

The brief and the full source of the main parts are in [SUBMISSION.md](SUBMISSION.md).

## Contents

1. [What the app does](#what-the-app-does)
2. [Run it](#run-it)
3. [The API](#the-api)
4. [Concepts](#concepts)
5. [What happens when you open a quote](#what-happens-when-you-open-a-quote)
6. [Automatic tests](#automatic-tests)
7. [Manual tests](#manual-tests)
8. [Verification log](#verification-log)
9. [One wrong assumption, caught and fixed](#one-wrong-assumption-caught-and-fixed)
10. [What breaks if the API changes](#what-breaks-if-the-api-changes)
11. [Known limits](#known-limits)
12. [Troubleshooting](#troubleshooting)

## What the app does

| Page | Needs sign-in | What you can do |
|---|---|---|
| `/login` | No | Sign in. You then go back to the page you first asked for. |
| `/quotes` | Yes | Add a quote, browse 20 per page with Previous and Next, search, open a quote with "View details" |
| `/quotes/:id` | Yes | See one quote with its ID, name, owner and created date |

Any other address goes to `/quotes`.

- **Search by quote number** (`22007` or `#22007`) finds any quote. **Search by name** filters the page you are on.
- **Quotes you add** appear on top of page 1, marked "Added by you", and also in their normal place on the last page.

## Run it

You need Node.js, the .NET 10 SDK and SQL Server Express.

**Terminal 1: the API**

```powershell
cd D:\thinkSchool\day-11\Task-2\QuotesApi
dotnet run --launch-profile http             # http://localhost:5159
```

**First time only: create a user** (choose your own values; the password needs at least 5 characters)

```powershell
$body = @{ email = 'me@example.com'; password = 'choose-a-password' } | ConvertTo-Json
Invoke-RestMethod http://localhost:5159/api/auth/register -Method Post -ContentType 'application/json' -Body $body
```

**Terminal 2: the app, once the API is up**

```powershell
cd D:\thinkSchool\day-16\piece-1\quotes-dashboard
npm install                                  # first time only
npm start                                    # http://localhost:4200
```

`npm start` prints the API it found: `[proxy] /api -> http://localhost:5159`.

## The API

| Request | Used for | Answer |
|---|---|---|
| `POST /api/auth/login` | Sign in | `access_token`, `refresh_token`, `expires_in`; 401 with an empty body if the details are wrong |
| `POST /api/auth/logout` | Sign out | 204 |
| `GET /api/quotes?page=1&size=20` | One page of the list | A plain JSON array, with no total |
| `GET /api/quotes/authors` | The total | One row per author; the app adds up `quoteCount` |
| `GET /api/quotes/{id}` | The details page and search by number | One quote; 404 with an empty body if there is none |
| `POST /api/quotes` | Add a quote | The saved quote |

One quote:

```json
{
  "id": 22007,
  "author": "Daniel Ashworth",
  "text": "Discipline grows stronger every time it is shared.",
  "createdAt": "2026-12-24T04:45:45.2033333",
  "ownerId": "1"
}
```

`id` is also the route parameter: `/quotes/22007` reads `/api/quotes/22007`.

`createdAt` is UTC, but the API sends it without a `Z`. The app adds the `Z`; without it, JavaScript would read the time as local time and show it 5½ hours early in India.

## Concepts

### Routing

The router shows a component based on the URL, without reloading the page. `:id` in `quotes/:id` is a placeholder: in `/quotes/22007` its value is `22007`.

The complete route configuration:

```ts
export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [signedOutGuard], title: 'Sign in · Quotes Dashboard' },
  { path: 'quotes', component: QuotesComponent, canActivate: [signedInGuard] },
  {
    path: 'quotes/:id', // the API's `id` field, as in GET /api/quotes/{id}
    // import(), never a static import: this is what puts the page in its own lazy chunk.
    loadComponent: () =>
      import('./quote-detail/quote-detail.component').then((m) => m.QuoteDetailComponent),
    canActivate: [signedInGuard],
  },
  { path: '**', redirectTo: 'quotes' },
];
```

### Lazy loading

The code for the details page is not downloaded when the app starts. It is fetched when the first quote is opened.

```ts
loadComponent: () =>
  import('./quote-detail/quote-detail.component').then((m) => m.QuoteDetailComponent),
```

The build sees `import()` and puts the page in its own file, a **chunk** of about 14 kB. A normal `import` at the top of the file would put the page back in the main bundle.

The page's *code* is downloaded once. The quote's *data* is requested every time a quote is opened.

### Functional guard

A guard is a function that runs before a route opens. It either allows the navigation or redirects.

```ts
export const signedInGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).isSignedIn() ||
  inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
```

- It uses the real session: there must be a token, and it must not have expired.
- `returnUrl` remembers the requested page. After sign-in, only addresses inside this app are accepted, so a link can't send the user to another site.
- It runs before the lazy file is downloaded, so a signed-out user never fetches that code.
- It protects navigation, not data. The API must do the real enforcement.

### Route parameters

A route parameter is always text, and anyone can type anything there. The app accepts only a positive whole number in plain digits, within JavaScript's safe integer range. Anything else shows "Invalid quote id" and never reaches the API.

The parameter is read as a stream, not once, because Angular reuses the same component when going from one quote to another. If the id changes while a request is running, the old request is cancelled.

### View Transitions

`withViewTransitions()` asks the browser to animate between two pages. A list card and its details page share a name, such as `quote-22007`, so the browser turns one into the other.

- The name must be unique on a page, so it includes the id.
- Browsers without this feature simply navigate.
- There is no animation for people who ask their system for reduced motion.

### Interceptors

Interceptors are functions that every request passes through. They add the sign-in token, retry a read when the API does not answer, and turn failures into clear messages.

### Signals

A signal holds a value and updates the page when it changes. Each request is held as one value that is either loading, failed or loaded, so an old error can never appear next to new data.

### Development proxy

The app runs on port 4200 and the API on 5159. The browser would block direct calls between them, so the development server forwards everything under `/api` to the API.

## What happens when you open a quote

```text
"View details" click
   ↓   the URL becomes /quotes/22007
Router matches quotes/:id
   ↓
Guard: signed in?            no  → /login?returnUrl=/quotes/22007
   ↓ yes
Lazy chunk is downloaded     (first time only)
   ↓
Is the id valid?             no  → "Invalid quote id", no API call
   ↓ yes
GET /api/quotes/22007        with the sign-in token
   ↓
Proxy: localhost:4200 → localhost:5159 → SQL Server
   ↓
200 → the quote is shown     404 → "Quote not found"     other error → "Try again"
```

## Automatic tests

```powershell
cd D:\thinkSchool\day-16\piece-1\quotes-dashboard
npx ng test --watch=false                    # 94 tests, no API needed
npx ng build                                 # "quote-detail-component" is listed under "Lazy chunk files"
```

| Area | What the tests cover |
|---|---|
| Guard and sign-in | Redirect with `returnUrl`, return after sign-in, unsafe `returnUrl` ignored, wrong password, expired session, sign out |
| Details page | Loading, loaded, invalid id, 404, retry after an error, cancelling an old request, a renamed `id` field |
| List | Loading, empty, errors, paging, total, a slow page not overwriting a newer one |
| Search | By name, by number, a missing number, only the final number is requested while typing |
| Adding a quote | Validation, API errors, shown on top, still there after a reload, removed when deleted |
| Requests | Token, retries, error messages, response format checks |

## Manual tests

Use any id from your own list where these steps say `22007`.

### 1. Guard

| Do this | Expected |
|---|---|
| Sign out, then open `/quotes/22007` | You land on `/login?returnUrl=%2Fquotes%2F22007` |
| Enter a wrong password | "Invalid email or password." |
| Sign in correctly | Quote 22007 opens, not the list |

### 2. Lazy loading

Open `/quotes`, press `F12` → **Network** → **JS**, reload the page, then clear the list.

| Do this | Expected |
|---|---|
| Click "View details" | One new `chunk-….js` appears |
| Go back, clear the list, open another quote | No new `chunk-….js` appears |

### 3. API call and route parameter

In **Network**, choose **Fetch/XHR**, and clear the list before each step.

| Open | Page shows | Network shows |
|---|---|---|
| Any quote | The quote | `/api/quotes/{id}` with the same id as the URL, status 200 |
| `/quotes/abc` | Invalid quote id | No `/api/quotes` call |
| `/quotes/0` | Invalid quote id | No `/api/quotes` call |
| `/quotes/999999` | Quote not found | Status 404 |

### 4. View Transition

| Do this | Expected |
|---|---|
| Click "View details", then "All quotes" | The card grows into the page and shrinks back |

### 5. List, search and adding

| Do this | Expected |
|---|---|
| Click Next, open a quote, go back | You are still on page 2 |
| Go to the last page | Next is disabled |
| Search a number from another page | That one quote appears |
| Search a name on the current page | Only the matching quotes on this page |
| Add a quote | It appears on top of page 1, marked "Added by you" |
| Reload the page | It is still there |

## Verification log

Run on 2026-12-24 in headless Chrome against the live API on port 5159, using the production build.

### 1. Authentication guard

| Test case | Actual result | Status |
|---|---|---|
| Signed-out user opens `/quotes/22007` | Redirected to `/login?returnUrl=%2Fquotes%2F22007`. No API call or lazy chunk request was made. | PASS |
| User signs in from that login page | Returned to `/quotes/22007`; `GET /api/quotes/22007` gave HTTP 200. | PASS |
| User with an expired session opens `/quotes/22009` | Redirected to login, with the original URL in `returnUrl`. | PASS |
| User signs out, then opens `/quotes` | Redirected to login. | PASS |

### 2. Lazy loading

| Test case | Actual result | Status |
|---|---|---|
| Open the quotes list | `chunk-UESNYBD4.js` (14 kB) was not requested. | PASS |
| Open the first quote | The chunk was requested, then `GET /api/quotes/22005` gave HTTP 200. | PASS |
| Open a second quote | The chunk was not requested again. | PASS |

### 3. Route parameters

| Address | Actual result | API request | Status |
|---|---|---|---|
| `/quotes/44008` | The quote is shown | HTTP 200 | PASS |
| `/quotes/` (no id) | The quotes list is shown | List only | PASS |
| `/quotes/%20` (blank id) | Invalid quote id | None | PASS |
| `/quotes/abc` | Invalid quote id | None | PASS |
| `/quotes/0` | Invalid quote id | None | PASS |
| `/quotes/-3` | Invalid quote id | None | PASS |
| `/quotes/1.5` | Invalid quote id | None | PASS |
| `/quotes/9007199254740992` | Invalid quote id | None | PASS |
| `/quotes/999999` | Quote not found | HTTP 404 | PASS |
| `/quotes/2147483648` | Quote not found | HTTP 404 | PASS |

### 4. View Transitions

| Test case | Actual result | Status |
|---|---|---|
| From the list to a quote | The card animates into the details page. | PASS |
| From a quote back to the list | The reverse animation runs. | PASS |
| Browser without View Transition support | Navigation works, without animation. | PASS |

### 5. Tests, build and list

| Check | Actual result | Status |
|---|---|---|
| `npx ng test --watch=false` | 94 of 94 tests passed | PASS |
| `npx ng build` | `quote-detail-component` is a lazy chunk of 14.06 kB | PASS |
| Next through every page | All 51 pages, showing all 1,001 quotes in the database at that time | PASS |

Covered by unit tests only: retry when the API is down, a renamed `id` field, unsafe `returnUrl` values, and switching quotes before the first answer arrives.

## One wrong assumption, caught and fixed

The code treated `createdAt` from `GET /api/quotes/{id}` as local time, but the API sends UTC.

- **Evidence:** `GET /api/quotes/22007` returns `"id": 22007, "createdAt": "2026-12-24T04:45:45.2033333"`, with no `Z`. The API saves it from `clock.UtcNow`.
- **Effect:** JavaScript reads a date without a time zone as local time. In India the page would show 4:45 AM instead of 10:15 AM.
- **Why tests missed it:** the only `createdAt` in the tests was written by hand with a `Z`, which the real API never sends.
- **Fix:** `toQuote()` in `quote.service.ts` marks the value as UTC, and a test uses a response recorded from the real API.

## What breaks if the API changes

| Change | What the user sees | What to update |
|---|---|---|
| The detail endpoint moves | **Misleading:** every quote says "Quote not found", because a wrong URL and a missing quote both give HTTP 404. The list still works. | `getQuote()` |
| `id` is renamed, e.g. to `quoteId` | The list and the details page show an error naming the missing `id`, not a blank page | `Quote` and `toQuote()` |
| `id` becomes text, e.g. a GUID | The same error, and `/quotes/<guid>` says "Invalid quote id" | Also `parseQuoteId()`, `getQuote()` and `quoteTransitionName()` |
| `author` or `text` is renamed or removed | The same kind of error, naming the expected fields | `Quote` and `toQuote()` |

TypeScript does not catch these, because it checks types only when the app is built, not what the API really sends. `toQuote()` checks every response while the app runs. To prevent surprises, change the API response, the `Quote` type, `toQuote()` and the recorded test response together.

## Known limits

- **Name search covers only the current page**, because the API has no name search.
- **Owner is an id, not a name**, because the API sends only `ownerId`.
- **"Added by you" is remembered per browser and per user.** In another browser, those quotes appear only in their normal place.
- **Quotes are public to read in the API.** The guard only controls the app's pages.
- **Quotes can't be deleted from the app.**
- **A session lasts 15 minutes.** After that, opening a page asks you to sign in again and then returns you to it.

## Troubleshooting

| Problem | Fix |
|---|---|
| "The Quotes API is not responding" | Start the API, then restart `npm start`; it chooses the port only when it starts |
| The wrong quotes appear | Check that `npm start` printed port 5159. To force it: `$env:QUOTES_API_PORT = '5159'; npm start` |
| "Invalid email or password." | Create a user first (see [Run it](#run-it)); each API has its own users |
| Register answers 409 | That email already exists, so sign in with it |
| The page is blank on the very first start | Refresh once; the development server was still preparing |
| No animation | Turn on Windows Settings → Accessibility → Visual effects → Animation effects |
