# Day 16 · Piece 2: State management, signals first

## 1. The brief I gave the agent

> Build a small signal-based state service for the quotes list in my existing Angular 21 Quotes Dashboard. Not a new app, and no dummy data.
>
> **Real API (Week 1, ASP.NET Core):**
> - `GET /api/quotes?page=N&size=N` returns `{ page, size, totalCount, totalPages, items }`
> - `GET /api/quotes/{id}`, `POST /api/quotes`, `DELETE /api/quotes/{id}`
> - A quote has `id` (number), `author` and `text`.
>
> **Requirements:**
> - Signals for quotes, loading, error, current page and total count; computed signals for anything derived.
> - Methods to load, create and delete.
> - Loading, success, error and empty states.
> - An older response must never overwrite newer state.
> - All HTTP stays in the existing `QuoteService`. No second service and no duplicate calls.
> - Testable, no new dependencies, and no NgRx unless there is a strong technical reason.
>
> **Constraints:** inspect the project first. Keep routing, sign-in and quote detail working. Keep the existing tests and add new ones. Run the tests and the production build.
>
> **Explain:** each signal, how the service uses `QuoteService`, the states, concurrency, one limitation, and when to move to NgRx.

## 2. The agent's output

### The store: `src/app/quotes/quotes.store.ts`

```ts
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, Subscription, tap } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import { AppError } from '../http/app-error';
import { CreateQuoteRequest, Quote, QuotesPage, RemoteData } from '../models/quote.model';
import { AddedQuotesService } from '../services/added-quotes.service';
import { QuoteService } from '../services/quote.service';
import { describeError } from './quote-view';

export const PAGE_SIZE = 20;

/**
 * State of the quotes list. Components read the signals and call the methods; only the store writes.
 * All HTTP stays in QuoteService:
 *   loadPage()  GET /api/quotes?page&size=20      create()  POST /api/quotes      delete()  DELETE /api/quotes/{id}
 *
 * In root, so the list and its page survive a visit to /quotes/:id.
 */
@Injectable({ providedIn: 'root' })
export class QuotesStore {
  private readonly quoteService = inject(QuoteService);
  private readonly added = inject(AddedQuotesService);
  private readonly auth = inject(AuthService);

  private listRequest?: Subscription;
  private countRequest?: Subscription;
  /** Who the state belongs to; undefined before the first open(). */
  private openedBy?: string | null;

  // ---- source state: private, so nothing outside can write it ----

  /** Loading, error or data as ONE value: they can't contradict each other. */
  private readonly listState = signal<RemoteData<QuotesPage>>({ status: 'idle' });
  private readonly pageState = signal(1);
  /** Total from countQuotes(), for APIs whose list has no totalCount. */
  private readonly counted = signal<number | null>(null);
  /** DELETE requests under way. A set, because several can run at once. */
  private readonly deletingIds = signal<ReadonlySet<number>>(new Set());
  /** Deleted for good. Filtered out of every answer, so a list read before the DELETE can't bring one back. */
  private readonly deletedIds = signal<ReadonlySet<number>>(new Set());
  private readonly deleteErrorState = signal<string | null>(null);

  readonly list = this.listState.asReadonly();
  readonly page = this.pageState.asReadonly();
  readonly deleteError = this.deleteErrorState.asReadonly();

  // ---- derived state ----

  readonly loading = computed(() => this.listState().status === 'loading');
  readonly error = computed(() => {
    const state = this.listState();
    return state.status === 'error' ? state : null;
  });
  readonly data = computed(() => {
    const state = this.listState();
    return state.status === 'loaded' ? state.data : null;
  });
  private readonly addedIds = computed(() => new Set(this.added.quotes().map((quote) => quote.id)));

  /** The page from the API. Page 1 also has this user's added quotes on top; without them they'd be on the last page. */
  readonly quotes = computed(() => {
    const deleted = this.deletedIds();
    const items = (this.data()?.items ?? []).filter((quote) => !deleted.has(quote.id));
    if (this.pageState() !== 1) return items;
    const ids = this.addedIds();
    return [...this.added.quotes(), ...items.filter((quote) => !ids.has(quote.id))];
  });
  readonly hasQuotes = computed(() => this.quotes().length > 0);
  /** The API answered and there is nothing to show. Not the same as "not loaded yet" or "failed". */
  readonly isEmpty = computed(() => this.data() !== null && !this.hasQuotes());

  /** Null while it is not known. */
  readonly totalCount = computed(() => {
    const data = this.data();
    if (!data) return null;
    if (data.totalCount !== null) return data.totalCount;
    if (isLastPage(data)) return (data.page - 1) * data.size + data.items.length;
    return this.counted();
  });
  readonly totalPages = computed(() => {
    const total = this.totalCount();
    return total === null ? null : Math.max(1, Math.ceil(total / PAGE_SIZE));
  });
  readonly canGoBack = computed(() => this.pageState() > 1 && !this.loading());
  readonly canGoForward = computed(() => {
    const data = this.data();
    if (!data) return false;
    const pages = this.totalPages();
    // Without a total, assume more while a full page comes back.
    return pages === null ? data.items.length === data.size : this.pageState() < pages;
  });

  isAdded(id: number): boolean {
    return this.addedIds().has(id);
  }

  /** For quotes shown from outside this list, such as a search by id. */
  isDeleted(id: number): boolean {
    return this.deletedIds().has(id);
  }

  isDeleting(id: number): boolean {
    return this.deletingIds().has(id);
  }

  // ---- load ----

  /** The list page opens: show what is already here at once, and refresh it in the background. */
  open(): void {
    const user = this.auth.email();
    if (user !== this.openedBy) this.reset();
    this.openedBy = user;
    this.deleteErrorState.set(null);
    this.added.refresh();
    this.loadPage(this.pageState(), true);
  }

  refresh(): void {
    this.added.refresh();
    this.loadPage(this.pageState());
  }

  /** The latest call wins: it cancels the previous request, so a slow page 1 can't overwrite page 2. */
  loadPage(page: number, inBackground = false): void {
    this.listRequest?.unsubscribe();
    this.pageState.set(page);
    if (!inBackground || this.data() === null) this.listState.set({ status: 'loading' });

    this.listRequest = this.quoteService.getQuotes(page, PAGE_SIZE).subscribe({
      next: (data) => {
        this.listState.set({ status: 'loaded', data });
        if (data.totalCount === null && !isLastPage(data)) this.loadTotal();
      },
      error: (error: unknown) =>
        this.listState.set({ status: 'error', ...describeError(error, 'the quotes list') }),
    });
  }

  // ---- create ----

  /**
   * Runs when subscribed. Errors go to the caller: the form shows them next to its fields.
   * The answer is the full quote, so page 1 shows it on top at once; the list reloads behind it.
   */
  create(request: CreateQuoteRequest): Observable<Quote> {
    return this.quoteService.createQuote(request).pipe(
      tap((quote) => {
        this.added.add(quote);
        if (this.listState().status !== 'idle') this.loadPage(1, this.pageState() === 1);
      }),
    );
  }

  // ---- delete ----

  /** The quote stays until the API confirms: only it knows whether this user may delete it. */
  delete(id: number): void {
    if (this.isDeleting(id)) return; // a second click
    this.deletingIds.update((ids) => new Set(ids).add(id));
    this.deleteErrorState.set(null);

    this.quoteService.deleteQuote(id).subscribe({
      next: () => this.onDeleted(id),
      error: (error: unknown) => {
        // 404: someone else deleted it first. The result is what the user asked for.
        if (error instanceof AppError && error.kind === 'notFound') return this.onDeleted(id);
        this.stopDeleting(id);
        this.deleteErrorState.set(describeDeleteError(error, id));
      },
    });
  }

  dismissDeleteError(): void {
    this.deleteErrorState.set(null);
  }

  private onDeleted(id: number): void {
    this.deletedIds.update((ids) => new Set(ids).add(id));
    this.added.remove(id);
    this.stopDeleting(id);
    // Reload: the next quote moves up from the following page, and the total changes.
    const page = this.pageState();
    const pageIsGone = page > 1 && this.isEmpty();
    this.loadPage(pageIsGone ? page - 1 : page, !pageIsGone);
  }

  private stopDeleting(id: number): void {
    this.deletingIds.update((ids) => new Set([...ids].filter((other) => other !== id)));
  }

  private loadTotal(): void {
    this.countRequest?.unsubscribe();
    this.countRequest = this.quoteService.countQuotes().subscribe({
      next: (total) => this.counted.set(total),
      error: () => this.counted.set(null), // paging still works, only without "of N"
    });
  }

  private reset(): void {
    this.listRequest?.unsubscribe();
    this.countRequest?.unsubscribe();
    this.listState.set({ status: 'idle' });
    this.pageState.set(1);
    this.counted.set(null);
    this.deletingIds.set(new Set());
    this.deletedIds.set(new Set());
  }
}

/** A page that is not full is the last one. An empty page past the end says nothing about the total. */
function isLastPage(data: QuotesPage): boolean {
  return data.items.length < data.size && (data.items.length > 0 || data.page === 1);
}

function describeDeleteError(error: unknown, id: number): string {
  if (error instanceof AppError && error.kind === 'forbidden') {
    return `Quote #${id} was not deleted: you can only delete quotes you added.`;
  }
  // Only a 4xx is a clear "no". After a 5xx or no answer, the DELETE may still have worked.
  const refused = error instanceof AppError && error.status >= 400 && error.status < 500;
  const outcome = refused ? 'was not deleted' : 'may not have been deleted';
  return `Quote #${id} ${outcome}. ${describeError(error, `quote #${id}`).message}`;
}
```

### Used by the component

```ts
export class QuotesComponent {
  readonly store = inject(QuotesStore);
  constructor() {
    this.store.open();
  }
}
```

```html
<button (click)="store.refresh()" [disabled]="store.loading()">Refresh</button>
<button [disabled]="store.isDeleting(quote.id)" (click)="askDelete(quote, deleteDialog)">Delete</button>
```

### When to adopt NgRx

| Use | When |
|---|---|
| **A signal service** (now) | One feature owns the state and a few methods change it. You can read the whole store in one file. |
| **NgRx SignalStore** | A third store needs the same loading, error, paging and delete code. Shared store features then replace the copies. |
| **NgRx Store** (actions, reducers, effects) | One event must change several features that shouldn't know about each other, or we need a history of every change to debug or audit. |

**The rule:** move when the same state code is copied for the third time (SignalStore), or when one event has to update three or more independent features (Store). The number of quotes or components is not a reason.

This app has one store, one feature and three operations, so NgRx would add a dependency and solve no problem we have.

**One limitation:** the state lives in one browser tab. If another user deletes a quote, this list shows it until the next refresh. NgRx would not fix that; polling or server push would.

## 3. Verification log

Run on 24 December 2026 by the coding agent in headless Chrome: production build, real Week-1 API, new SQL Server database.

| State or edge | What happened |
|---|---|
| **Empty** | New database: "No quotes yet" |
| **Loading** | `GET /api/quotes?page=1&size=20` held back: placeholder cards, Refresh disabled |
| **Success** | `totalCount` 41, shown as "Page 1 of 3" |
| **Error** | API stopped: "Couldn't load quotes" and "Offline". API started, Try again: the list returned |
| **Concurrent load** | Page 1 held back, then Next: page 1's request was cancelled and page 2 stayed |
| **Concurrent delete** | #6 finished while #5 was still running; a second click on #5 sent no second DELETE |
| **Delete 403** | Someone else's quote stayed, with the reason |
| **Delete 404** | A quote that was already gone left the list, with no error |
| **Last quote on the last page** | Went back from page 3 to page 2 of 2 |

17 of 17 browser checks and 113 of 113 unit tests passed. The production build succeeded.

The "Are you sure you want to delete this quote?" pop-up was added after those 17 checks. It was checked in Chrome with faked API answers: Cancel and Esc send nothing, and "Yes, delete" sends one DELETE.

**My own run, same day:** `npx ng test --watch=false` gave 113 of 113 and `npx ng build` succeeded. I also used the app against my later API on port 5159 (Day 12, about 1,000 quotes). Its list is a plain array of `{ id, author, text, createdAt, ownerId }` with no `totalCount`, so the store asks for the total separately. From the API's log:

```
POST /api/auth/login      200
GET  /api/quotes          200 in 161 ms
GET  /api/quotes/44011    200 in 135 ms   (a quote I added, read again by id)
GET  /api/quotes/authors  200 in 81 ms    (the counts are added up for the total)
POST /api/auth/logout     204
```

### One bug caught and fixed

The agent assumed that removing a quote from the store removes it from the screen. But a search by quote number shows the answer of `GET /api/quotes/{id}`, which is outside the store's list. After a successful `DELETE`, that card stayed.

A new test showed it (`expected 1 to be +0` cards). The fix is `isDeleted(id)` on the store, which the search result now checks.

### What breaks if the Week-1 API contract changes

- **`items`, `totalCount`, `id`, `author` or `text` renamed:** the list shows an error saying what was expected. It does not look empty.
- **`page` or `size` renamed in the query:** a silent failure. The API falls back to its defaults, so Next can keep showing the first page.
- **DELETE returns 404 instead of 403 for someone else's quote:** the worst case. The store reads 404 as "already gone" and hides a quote that still exists.
