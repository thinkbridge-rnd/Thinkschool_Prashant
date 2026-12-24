# Day 16 · Piece 1: Routing, lazy loading, guards (submission)

The quotes dashboard has a new page per quote, `/quotes/:id`, running against my real API (`day-11/Task-2/QuotesApi`, `http://localhost:5159`). My brief named port 5158 (Task-1). I moved to 5159 afterwards because my new quote data is there; both APIs have the same list and detail endpoints and the same fields. It is lazy-loaded, protected by a functional guard, and joined to the list by a View Transition.

---

## (1) My brief to the agent

````markdown
# Day 16 — Routing, Lazy Loading, Guards and View Transitions

Work on my existing Angular 21 Quotes Dashboard project. Do not create a new application or unnecessarily rewrite existing components.

## 1. Real Backend API
Use my actual ASP.NET Core Week-1 API. Base URL: http://localhost:5158

List endpoint: GET /api/quotes?page=1&size=10
The list endpoint returns a plain JSON array of quotes. Each quote contains: id, author, text, createdAt, ownerId.

Detail endpoint: GET /api/quotes/{id}
Use `id` as the actual route parameter and backend identifier. Do not invent fields such as `quoteId`.
Preserve the existing API proxy and ensure it targets the correct backend port.

## 2. Routing
Configure Angular standalone routes: /quotes (list), /quotes/:id (individual quote details), /login.
Use the existing Quotes component. Create a separate standalone QuoteDetailComponent.

## 3. Lazy Loading
Use loadComponent() to lazy-load the quote detail component. Do not eagerly import it into the main application.

## 4. Authentication Guard
Implement a functional CanActivateFn guard. Reuse the existing authentication service and token source.
If authenticated, allow navigation. If not, redirect to /login and preserve the requested URL in a returnUrl query parameter.
Do not use a hardcoded authentication result.

## 5. Route Parameters and API Integration
Read the id parameter using ActivatedRoute. Validate that it is a positive safe integer.
Use the existing QuoteService to call GET /api/quotes/{id}.
Handle loading, invalid ID, HTTP 404 and other API errors. Do not use mock quote data.

## 6. View Transitions
Enable them with withViewTransitions(). Add a shared, unique view-transition-name for each quote card and its detail view.
Preserve browser fallback behavior.

## 7. Code Quality
Angular 21 standalone; reuse services, models, components; preserve interceptors and signals; no duplicate services,
no unnecessary dependencies; proper types; proper error handling.

## 8. Verification
Provide the code, build and test results, and steps to verify the guard, the lazy chunk, and valid/invalid/nonexistent ids.
Do not claim that anything was tested unless it was actually executed.
Finally, inspect your own changes for wrong endpoints, wrong id fields, eager imports, broken functionality and
authentication assumptions, and fix any problems before reporting completion.
````

---

## (2) The code

### Routes: `app.routes.ts`

```ts
import { Routes } from '@angular/router';

import { signedInGuard, signedOutGuard } from './auth/auth.guards';
import { LoginComponent } from './auth/login.component';
import { QuotesComponent } from './quotes/quotes.component';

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

### Guard: `auth/auth.guards.ts`

```ts
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from './auth.service';

/**
 * /quotes and /quotes/:id need a session; otherwise go to /login, which returns to the requested URL.
 * This is for navigation only: the API must do the real enforcement (its quote GETs are public).
 */
export const signedInGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).isSignedIn() ||
  inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });

/** /login is pointless once signed in. */
export const signedOutGuard: CanActivateFn = () =>
  !inject(AuthService).isSignedIn() || inject(Router).createUrlTree(['/quotes']);
```

### Detail page: `quote-detail/quote-detail.component.ts`

```ts
import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { BehaviorSubject, Observable, catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';

import { Quote, RemoteData } from '../models/quote.model';
import { avatarHue, describeError, initials, parseQuoteId, quoteTransitionName } from '../quotes/quote-view';
import { QuoteService } from '../services/quote.service';

/** /quotes/:id, one quote from GET /api/quotes/{id}. Loaded lazily: see app.routes.ts. */
@Component({
  selector: 'app-quote-detail',
  imports: [DatePipe, RouterLink],
  templateUrl: './quote-detail.component.html',
  // The list's stylesheet has the shared look: hero, panel, detail card, skeleton, states.
  styleUrls: ['../quotes/quotes.component.css', './quote-detail.component.css'],
})
export class QuoteDetailComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly route = inject(ActivatedRoute);
  private readonly title = inject(Title);

  // An observable, not the snapshot: going from /quotes/1 to /quotes/2 reuses this component.
  private readonly id$ = this.route.paramMap.pipe(map((params) => parseQuoteId(params.get('id'))));
  private readonly reload$ = new BehaviorSubject<void>(undefined);

  /** Null when the URL does not contain a usable id. */
  readonly id = toSignal(this.id$, { requireSync: true });

  /** 'idle' only for an invalid id, which is never sent to the API. */
  readonly state = toSignal(
    combineLatest([this.id$, this.reload$]).pipe(
      // switchMap cancels the previous request, so a slow answer can't replace a newer quote.
      switchMap(([id]) => (id === null ? of<RemoteData<Quote>>({ status: 'idle' }) : this.load(id))),
    ),
    { requireSync: true },
  );

  readonly quote = computed(() => {
    const state = this.state();
    return state.status === 'loaded' ? state.data : null;
  });
  readonly failure = computed(() => {
    const state = this.state();
    return state.status === 'error' ? state : null;
  });
  /** On the panel, not the quote: it must exist while the quote is still loading, when the transition starts. */
  readonly transitionName = computed(() => {
    const id = this.id();
    return id === null ? null : quoteTransitionName(id);
  });

  readonly initials = initials;
  readonly avatarHue = avatarHue;

  constructor() {
    effect(() => {
      const quote = this.quote();
      this.title.setTitle(quote ? `#${quote.id} · ${quote.author} — Quotes Dashboard` : 'Quote — Quotes Dashboard');
    });
  }

  retry(): void {
    this.reload$.next();
  }

  private load(id: number): Observable<RemoteData<Quote>> {
    return this.quoteService.getQuote(id).pipe(
      map((data): RemoteData<Quote> => ({ status: 'loaded', data })),
      catchError((error: unknown) =>
        of<RemoteData<Quote>>({ status: 'error', ...describeError(error, `quote #${id}`) }),
      ),
      startWith<RemoteData<Quote>>({ status: 'loading' }),
    );
  }
}
```

### Detail template: `quote-detail/quote-detail.component.html`

```html
<header class="hero">
  <div class="hero__inner">
    <div>
      <p class="eyebrow">Quotes Dashboard</p>
      <h1>{{ id() === null ? 'Quote' : 'Quote #' + id() }}</h1>
    </div>
    <a class="btn btn--light back" routerLink="/quotes">‹ All quotes</a>
  </div>
</header>

<main class="page">
  <section class="panel" aria-label="Quote" aria-live="polite" [style.view-transition-name]="transitionName()">
    @switch (state().status) {
      @case ('idle') {
        <div class="state state--error" role="alert">
          <div class="state__icon" aria-hidden="true">!</div>
          <div>
            <h2>Invalid quote id</h2>
            <p>A quote id is a whole number of 1 or more, as in /quotes/5.</p>
          </div>
        </div>
      }
      @case ('loading') {
        <p class="visually-hidden" role="status">Loading quote #{{ id() }}…</p>
        <div class="detail skeleton skeleton--detail" aria-hidden="true">
          <span class="skeleton__line"></span>
          <span class="skeleton__line"></span>
          <span class="skeleton__line skeleton__line--short"></span>
        </div>
      }
      @case ('error') {
        @if (failure(); as failure) {
          <div
            class="state"
            [class.state--error]="!failure.notFound"
            [class.state--empty]="failure.notFound"
            role="alert"
          >
            <div class="state__icon" aria-hidden="true">{{ failure.notFound ? '?' : '!' }}</div>
            <div>
              <h2>{{ failure.notFound ? 'Quote not found' : 'Couldn’t load this quote' }}</h2>
              <p>{{ failure.message }}</p>
              @if (!failure.notFound) {
                <button type="button" class="btn" (click)="retry()">Try again</button>
              }
            </div>
          </div>
        }
      }
      @case ('loaded') {
        @if (quote(); as quote) {
          <article class="detail" [style.--hue]="avatarHue(quote.author)">
            <span class="detail__mark" aria-hidden="true">“</span>
            <blockquote class="detail__text">{{ quote.text }}</blockquote>
            <p class="detail__author">
              <span class="avatar avatar--xl" aria-hidden="true">{{ initials(quote.author) }}</span>
              {{ quote.author }}
            </p>
          </article>
          <dl class="facts">
            <div>
              <dt>Quote ID</dt>
              <dd>#{{ quote.id }}</dd>
            </div>
            <div>
              <dt>Name</dt>
              <dd>{{ quote.author }}</dd>
            </div>
            <div>
              <dt>Owner</dt>
              <dd>{{ quote.ownerId ?? 'No owner' }}</dd>
            </div>
            <div>
              <dt>Created</dt>
              <dd>{{ quote.createdAt ? (quote.createdAt | date: 'd MMMM y, h:mm a') : 'Not recorded' }}</dd>
            </div>
          </dl>
        }
      }
    }
  </section>
</main>
```

---

## (3) Verification log

Run on 2026-12-24 in headless Chrome against the live API on `:5159`, using the production build.

| Check | Result |
|---|---|
| Guard redirect: signed out, open `/quotes/22007` | Goes to `/login?returnUrl=%2Fquotes%2F22007`. No API call and no detail chunk requested. |
| Guard pass: sign in from there | Lands on `/quotes/22007`; `GET /api/quotes/22007` returns 200. |
| Guard, expired session: stored expiry set to the past | `/quotes/22009` goes to `/login?returnUrl=%2Fquotes%2F22009`. |
| Guard after sign out | `/quotes` goes to `/login`. |
| Lazy chunk, list page | `chunk-UESNYBD4.js` (14.06 kB, "quote-detail-component") is **not** requested. |
| Lazy chunk, first quote opened | `chunk-UESNYBD4.js` is requested, then `GET /api/quotes/22005` returns 200. |
| Lazy chunk, second quote opened | Not requested again. |
| Invalid ids: `abc`, `0`, `-3`, `1.5`, `9007199254740992` | "Invalid quote id". No API call. |
| Nonexistent ids: `999999`, `2147483648` | API returns 404; the page says "Quote not found". |
| View Transition, list to detail and back | `quote-22005` captured in both the old and the new page each way, so the card morphs. |
| No View Transition support (`startViewTransition` removed) | Navigation still works, without animation. |
| Paging | 20 quotes per page (my brief said 10; I changed it afterwards). Clicking Next through all 51 pages showed all 1,001 quotes. Next is off on the last page. |
| Back from a quote on page 50 | Returns to page 50. |
| Layout | The "Add a quote" form is above the list. The old detail pane is gone: a card or its "View details" button opens `/quotes/:id`. |
| Search by id: `31925`, from page 1 | Found with `GET /api/quotes/31925`. `999999` says "No quote #999999". |
| Search by name | Filters the page shown, without a request. The API has no name search. |
| Add a quote | It appears first on page 1, marked "Added by you", and stays there after a reload. After deleting it through the API, it leaves the list. |
| Browser console errors | None. |

Unit tests: 94 passed. (There were 74 before this piece. The tests for the old detail pane went away with it.) `ng build` succeeds.

Covered by unit tests only, not in the browser: an API that is down with "Try again", a renamed `id` field, unsafe `returnUrl` values, and moving from one quote to another before the first answer arrives.

---

## (4) One wrong assumption that was caught and fixed

**The code read `createdAt` as local time, but `GET /api/quotes/{id}` sends UTC without saying so.**

- On `:5158`, `GET /api/quotes/1` returns `"createdAt": "2026-12-18T09:18:32.5533333"`, with no `Z`. The API sets the value from `clock.UtcNow` (`QuoteFactory.cs`), and SQL Server drops the time zone.
- JavaScript reads a date-time without a zone as local time. In India every quote would have shown 9:18 AM instead of 2:48 PM.
- The mocked tests could not show this: their only `createdAt` was hand-written with a `Z`, which the real API never sends.
- Fix: `toQuote()` in `quote.service.ts` marks the value as UTC. The test now uses a response recorded from `:5158` (`testing/contract/api-5158-list.json`).

---

## (5) What breaks if the detail route or the id field changes

| Change in the API | What the user sees | What to change |
|---|---|---|
| `id` renamed (e.g. `quoteId`) | List and detail both show an error naming the missing `id`. Never a blank page or `/quotes/undefined`, because `toQuote()` checks the response at runtime. | `Quote` and `toQuote()` |
| `id` becomes a GUID or string | The same error, and `/quotes/<guid>` says "Invalid quote id". | Also `parseQuoteId()`, `getQuote(id: number)` and `quoteTransitionName()` |
| Detail route moves (e.g. `/api/quotes/by-id/{id}`) | **Misleading:** every quote says "Quote not found", because a wrong URL and a missing quote are both an empty 404. The list keeps working. | `getQuote()` in `quote.service.ts` |

TypeScript catches none of these, because the response type is only a compile-time claim. The same goes for renaming `:id` in `app.routes.ts` alone: `paramMap.get('id')` becomes `null` and every quote page says "Invalid quote id". The detail page tests fail in that case.

The guard protects navigation only. This API's `GET /api/quotes` and `GET /api/quotes/{id}` are public, so anyone can read quotes without the app.
