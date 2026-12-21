# Day 13 · Piece 2: A real component from a spec (submission)

A quotes **list + detail** component in Angular 21, built against my real Week-1 Quotes API (`day-5/piece-6/QuotesApi`, `http://localhost:5235`). It uses signals for loading, error and data, `inject()` for the service, and a typed model with no `any`.

---

## (1) My brief to the agent

**Real endpoints and fields named in the brief:**

| Endpoint | Returns | Edge responses (checked with curl against :5235) |
|---|---|---|
| `GET /api/quotes?page={page}&size={size}` | `{ page, size, totalCount, totalPages, items: [ { id, author, text } ] }` | `size=0` → 400 ValidationProblem |
| `GET /api/quotes/{id}` (route `{id:int}`) | `{ id, author, text }` | `/1` → **404, empty body** (row 1 is soft-deleted). `/0` → 400 problem+json `{"errors":{"id":["ID must be greater than zero."]}}`. `/abc` → **401** (fails the `{id:int}` constraint and hits the fallback auth policy) |

**Brief, verbatim:**

# Day 13 · Piece 2: Quotes list + detail component (Angular 21 signals)

Act as a senior Angular 21 developer. Work in `day-13/piece-2/quotes-dashboard` (a standalone, zoneless Angular 21 app that piece-1 already set up).

## Backend: my real Week-1 Quotes API (`day-5/piece-6/QuotesApi`, http://localhost:5235)
- `GET /api/quotes?page={page}&size={size}`: anonymous. Returns `PagedQuotesResponse`:
  `{ page, size, totalCount, totalPages, items: [ { id, author, text } ] }`.
  Returns a 400 ValidationProblem if page < 1 or size is outside 1..100.
- `GET /api/quotes/{id}` (route `{id:int}`): anonymous. Returns `QuoteResponse` `{ id, author, text }`.
  Returns 404 if the quote is missing or soft-deleted, and 400 ValidationProblem if id <= 0.
- C# records: `QuoteResponse(int Id, string Author, string Text)` and
  `PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items)`, serialized as camelCase.
- The API has no CORS policy. Keep the existing dev proxy and use relative `/api/...` URLs.

## Build
1. A **list + detail** component: a paged list on the left (5 per page, Previous/Next) and the selected quote's detail on the right, loaded from `GET /api/quotes/{id}`.
2. **Signals for loading / error / data**, for the list AND for the detail. Derive view values with `computed()`. Use `effect()` only for side effects.
3. **`inject()`** for `QuoteService` and `HttpClient`. No constructor-parameter injection.
4. **Typed model, no `any`.** Interfaces for `Quote` and `PagedQuotesResponse` that match the C# records. Don't trust `http.get<T>` blindly.
5. New control flow only (`@if` / `@for … track quote.id` / `@switch` / `@empty`). Standalone, zoneless, no NgModule.
6. States to handle visibly: loading, error (with retry), empty list, quote not found.
7. **Races:** list and detail can interleave (e.g. changing pages or refreshing while a detail is loading; clicking quote A then B quickly). A stale response must never overwrite a newer one.

## Verify before you claim it works
- Unit tests (Vitest + HttpTestingController) for loading / error / empty / not-found / the races.
- `ng build` with no warnings.
- Run it against the live API on :5235 and report what you actually saw. List any assumptions about the contract.

---

## (2) The agent's output (component + service)

These are the exact current files, after the fixes in the verification log. Path prefix: `day-13/piece-2/quotes-dashboard/src/app/`.

### `quotes/quotes.component.ts`: signals, `computed`, `effect`, `inject()`, race guards

```ts
import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Title } from '@angular/platform-browser';
import { Subscription } from 'rxjs';

import { Quote, QuotesPage, RemoteData } from '../models/quote.model';
import { QuoteService, UnexpectedResponseShapeError } from '../services/quote.service';

export const PAGE_SIZE = 5;
const APP_TITLE = 'Quotes Dashboard';

@Component({
  selector: 'app-quotes',
  imports: [DatePipe],
  templateUrl: './quotes.component.html',
  styleUrl: './quotes.component.css',
})
export class QuotesComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly title = inject(Title);
  private readonly destroyRef = inject(DestroyRef);

  private listRequest?: Subscription;
  private detailRequest?: Subscription;

  // ---- source state (writable signals) ----
  /** Loading / error / data of GET /api/quotes?page&size. */
  readonly list = signal<RemoteData<QuotesPage>>({ status: 'idle' });
  /** Loading / error / data of GET /api/quotes/{id}. */
  readonly detail = signal<RemoteData<Quote>>({ status: 'idle' });
  readonly page = signal(1);
  readonly selectedId = signal<number | null>(null);
  readonly searchTerm = signal('');

  readonly skeletons = Array.from({ length: PAGE_SIZE }, (_, index) => index);

  // ---- derived state (computed) ----
  readonly listPage = computed(() => {
    const state = this.list();
    return state.status === 'loaded' ? state.data : null;
  });
  readonly quotes = computed(() => this.listPage()?.items ?? []);
  readonly listLoading = computed(() => this.list().status === 'loading');
  readonly listError = computed(() => {
    const state = this.list();
    return state.status === 'error' ? state.message : '';
  });

  readonly detailQuote = computed(() => {
    const state = this.detail();
    return state.status === 'loaded' ? state.data : null;
  });
  readonly detailError = computed(() => {
    const state = this.detail();
    return state.status === 'error' ? state : null;
  });

  readonly filteredQuotes = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const quotes = this.quotes();
    if (!term) {
      return quotes;
    }
    return quotes.filter(
      (quote) => quote.author.toLowerCase().includes(term) || quote.text.toLowerCase().includes(term),
    );
  });

  readonly canGoBack = computed(() => this.page() > 1 && !this.listLoading());
  readonly canGoForward = computed(() => {
    const data = this.listPage();
    if (!data || this.listLoading()) {
      return false;
    }
    // Paged API: we know the page count. List API: assume more while a full page comes back.
    return data.totalPages !== null ? this.page() < data.totalPages : data.items.length === data.size;
  });

  readonly pageLabel = computed(() => {
    const total = this.listPage()?.totalPages;
    return total ? `Page ${this.page()} of ${total}` : `Page ${this.page()}`;
  });

  readonly sourceLabel = computed(() => {
    switch (this.listPage()?.source) {
      case 'paged':
        return 'Paged API · days 1–7';
      case 'list':
        return 'List API · days 11–12';
      default:
        return this.list().status === 'error' ? 'Offline' : 'Connecting…';
    }
  });

  constructor() {
    // effect() for a side effect outside Angular's view: the browser tab title.
    effect(() => {
      const state = this.detail();
      this.title.setTitle(
        state.status === 'loaded' ? `#${state.data.id} · ${state.data.author} — ${APP_TITLE}` : APP_TITLE,
      );
    });

    this.destroyRef.onDestroy(() => {
      this.listRequest?.unsubscribe();
      this.detailRequest?.unsubscribe();
    });

    this.loadPage(1);
  }

  // ---- list: GET /api/quotes?page&size ----

  loadPage(page: number): void {
    // Cancel the previous list request: a slow page-1 answer must not overwrite page 2.
    this.listRequest?.unsubscribe();
    this.page.set(page);
    this.list.set({ status: 'loading' });

    this.listRequest = this.quoteService.getQuotes(page, PAGE_SIZE).subscribe({
      next: (data) => {
        if (this.page() !== page) return; // belt and braces: ignore an answer for a page we left
        this.list.set({ status: 'loaded', data });
      },
      error: (error: unknown) => {
        if (this.page() !== page) return;
        this.list.set({ status: 'error', ...describeError(error, 'the quotes list') });
      },
    });
  }

  refresh(): void {
    this.loadPage(this.page());
  }

  nextPage(): void {
    if (this.canGoForward()) this.loadPage(this.page() + 1);
  }

  previousPage(): void {
    if (this.canGoBack()) this.loadPage(this.page() - 1);
  }

  // ---- detail: GET /api/quotes/{id} ----

  select(id: number, force = false): void {
    if (!force && this.selectedId() === id && this.detail().status !== 'error') {
      return;
    }
    // Cancel the previous detail request: clicking A then B must end on B,
    // even if A's response arrives last.
    this.detailRequest?.unsubscribe();
    this.selectedId.set(id);
    this.detail.set({ status: 'loading' });

    this.detailRequest = this.quoteService.getQuote(id).subscribe({
      next: (quote) => {
        if (this.selectedId() !== id) return; // belt and braces
        this.detail.set({ status: 'loaded', data: quote });
      },
      error: (error: unknown) => {
        if (this.selectedId() !== id) return;
        this.detail.set({ status: 'error', ...describeError(error, `quote #${id}`) });
      },
    });
  }

  retryDetail(): void {
    const id = this.selectedId();
    if (id !== null) {
      this.select(id, true);
    }
  }

  closeDetail(): void {
    this.detailRequest?.unsubscribe();
    this.selectedId.set(null);
    this.detail.set({ status: 'idle' });
  }

  /** "Open quote #" box. The API route is /{id:int}: a non-number would hit a different route (401), so check first. */
  openById(value: string): void {
    const id = Number(value.trim());
    if (!Number.isInteger(id) || id < 1) {
      this.detailRequest?.unsubscribe();
      this.selectedId.set(null);
      this.detail.set({ status: 'error', message: 'Enter a quote id: a whole number of 1 or more.', notFound: false });
      return;
    }
    this.select(id);
  }

  // ---- search ----

  onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }

  clearSearch(): void {
    this.searchTerm.set('');
  }

  // ---- view helpers ----

  initials(name: string): string {
    const parts = name.replace(/\./g, ' ').split(/\s+/).filter(Boolean);
    const letters = parts.length > 1 ? parts[0][0] + parts[parts.length - 1][0] : (parts[0] ?? '?').slice(0, 2);
    return letters.toUpperCase();
  }

  /** Stable colour per author. */
  avatarHue(name: string): number {
    let hash = 0;
    for (const char of name) {
      hash = (hash * 31 + char.charCodeAt(0)) % 360;
    }
    return hash;
  }
}

/** Turns an HTTP or contract error into a message for the user. `what` names the thing being loaded. */
export function describeError(error: unknown, what: string): { message: string; notFound: boolean } {
  const fail = (message: string, notFound = false) => ({ message, notFound });

  if (error instanceof UnexpectedResponseShapeError) {
    return fail(`The API answered, but in a format this app can't read: ${error.message}`);
  }
  if (!(error instanceof HttpErrorResponse)) {
    return fail(`Something went wrong while loading ${what}.`);
  }

  switch (error.status) {
    case 0:
      return fail('Cannot reach the Quotes API. Start the API first, then restart npm start.');
    case 400:
      return fail(`The API rejected the request for ${what} (400): ${validationText(error) ?? 'validation error'}.`);
    case 401:
    case 403:
      return fail(`The API refused access to ${what} (${error.status}).`);
    case 404:
      // Week-1 GET /api/quotes/{id} answers 404 with an EMPTY body for a missing or soft-deleted quote.
      return fail(`${capitalise(what)} was not found. It may have been deleted since the list loaded.`, true);
  }

  // Backend down behind the dev proxy: the proxy answers 500 text/plain. A real ASP.NET Core 500 is problem+json.
  const fromProxy = !(error.headers?.get('Content-Type') ?? '').includes('json');
  if (error.status === 502 || error.status === 504 || (error.status === 500 && fromProxy)) {
    return fail('The Quotes API is not responding. Start the API first, then restart npm start.');
  }
  return fail(`The Quotes API returned ${error.status} ${error.statusText} for ${what}.`);
}

/** First message of an ASP.NET Core ValidationProblem: { errors: { field: [message] } }. */
function validationText(error: HttpErrorResponse): string | null {
  const body: unknown = error.error;
  if (typeof body !== 'object' || body === null || !('errors' in body)) return null;
  const errors: unknown = body.errors;
  if (typeof errors !== 'object' || errors === null) return null;
  for (const messages of Object.values(errors)) {
    if (Array.isArray(messages) && typeof messages[0] === 'string') return messages[0];
  }
  return null;
}

function capitalise(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1);
}
```

### `quotes/quotes.component.html`: list + detail template

```html
<header class="hero">
  <div class="hero__inner">
    <div class="hero__text">
      <p class="eyebrow">Angular 21 · signals · list + detail</p>
      <h1>Quotes Dashboard</h1>
      <p class="hero__subtitle">
        Live from your Quotes API
        <span class="source-badge" [class.source-badge--error]="list().status === 'error'">
          <span class="source-badge__dot" aria-hidden="true"></span>
          {{ sourceLabel() }}
        </span>
      </p>
    </div>

    <button type="button" class="btn btn--light" (click)="refresh()" [disabled]="listLoading()">
      <svg class="btn__icon" [class.btn__icon--spin]="listLoading()" viewBox="0 0 24 24" aria-hidden="true">
        <path d="M20 12a8 8 0 1 1-2.34-5.66M20 4v5h-5" />
      </svg>
      @if (listLoading()) {
        Loading…
      } @else {
        Refresh
      }
    </button>
  </div>
</header>

<main class="layout">
  <!-- ================= LIST: GET /api/quotes?page&size ================= -->
  <section class="panel list-panel" aria-labelledby="list-heading">
    <div class="panel__head">
      <h2 id="list-heading">Quotes</h2>
      @if (listPage(); as data) {
        <span class="counts">
          @if (data.totalCount !== null) {
            {{ data.totalCount }} total
          } @else {
            {{ data.items.length }} on this page
          }
        </span>
      }
    </div>

    <div class="search">
      <svg class="search__icon" viewBox="0 0 24 24" aria-hidden="true">
        <circle cx="11" cy="11" r="7" />
        <path d="m20 20-3.5-3.5" />
      </svg>
      <label class="visually-hidden" for="quote-search">Search this page by author or text</label>
      <input
        id="quote-search"
        type="search"
        placeholder="Search this page…"
        autocomplete="off"
        [value]="searchTerm()"
        (input)="onSearch($event)"
      />
      @if (searchTerm()) {
        <button type="button" class="search__clear" (click)="clearSearch()" aria-label="Clear search">×</button>
      }
    </div>

    @switch (list().status) {
      @case ('loading') {
        <p class="visually-hidden" role="status">Loading quotes…</p>
        <ul class="quote-list" aria-hidden="true">
          @for (n of skeletons; track n) {
            <li class="skeleton"><span class="skeleton__line"></span><span class="skeleton__line skeleton__line--short"></span></li>
          }
        </ul>
      }
      @case ('error') {
        <div class="state state--error" role="alert">
          <div class="state__icon" aria-hidden="true">!</div>
          <div>
            <h3>Couldn’t load quotes</h3>
            <p>{{ listError() }}</p>
            <button type="button" class="btn" (click)="refresh()">Try again</button>
          </div>
        </div>
      }
      @case ('loaded') {
        @if (quotes().length === 0) {
          <div class="state state--empty">
            <div class="state__icon" aria-hidden="true">“</div>
            <div>
              <h3>No quotes {{ page() > 1 ? 'on this page' : 'yet' }}</h3>
              <p>The API answered with an empty list.</p>
              @if (page() > 1) {
                <button type="button" class="btn" (click)="loadPage(1)">Back to page 1</button>
              }
            </div>
          </div>
        } @else {
          <ul class="quote-list">
            @for (quote of filteredQuotes(); track quote.id) {
              <li>
                <button
                  type="button"
                  class="quote-row"
                  [class.quote-row--active]="selectedId() === quote.id"
                  [attr.aria-pressed]="selectedId() === quote.id"
                  [style.--hue]="avatarHue(quote.author)"
                  (click)="select(quote.id)"
                >
                  <span class="avatar" aria-hidden="true">{{ initials(quote.author) }}</span>
                  <span class="quote-row__body">
                    <span class="quote-row__text">{{ quote.text }}</span>
                    <span class="quote-row__author">{{ quote.author }}</span>
                  </span>
                  <span class="quote-row__id">#{{ quote.id }}</span>
                </button>
              </li>
            } @empty {
              <li class="state state--empty state--inline">
                <div>
                  <h3>No quotes on this page match “{{ searchTerm() }}”</h3>
                  <button type="button" class="btn" (click)="clearSearch()">Clear search</button>
                </div>
              </li>
            }
          </ul>
        }
      }
    }

    <nav class="pager" aria-label="Pages">
      <button type="button" class="btn btn--ghost" (click)="previousPage()" [disabled]="!canGoBack()">‹ Previous</button>
      <span class="pager__label">{{ pageLabel() }}</span>
      <button type="button" class="btn btn--ghost" (click)="nextPage()" [disabled]="!canGoForward()">Next ›</button>
    </nav>
  </section>

  <!-- ================= DETAIL: GET /api/quotes/{id} ================= -->
  <section class="panel detail-panel" aria-labelledby="detail-heading" aria-live="polite">
    <div class="panel__head">
      <h2 id="detail-heading">Detail</h2>
      <form class="open-by-id" (submit)="$event.preventDefault(); openById(idInput.value)">
        <label class="visually-hidden" for="open-id">Open quote by id</label>
        <input id="open-id" #idInput type="text" inputmode="numeric" placeholder="Quote #" autocomplete="off" />
        <button type="submit" class="btn btn--ghost">Open</button>
      </form>
    </div>

    @switch (detail().status) {
      @case ('idle') {
        <div class="state state--empty detail-empty">
          <div class="state__icon" aria-hidden="true">→</div>
          <div>
            <h3>Pick a quote</h3>
            <p>Select a quote from the list, or open one by its id.</p>
          </div>
        </div>
      }
      @case ('loading') {
        <p class="visually-hidden" role="status">Loading quote #{{ selectedId() }}…</p>
        <div class="detail skeleton skeleton--detail" aria-hidden="true">
          <span class="skeleton__line"></span>
          <span class="skeleton__line"></span>
          <span class="skeleton__line skeleton__line--short"></span>
        </div>
      }
      @case ('error') {
        @if (detailError(); as failure) {
          <div class="state" [class.state--error]="!failure.notFound" [class.state--empty]="failure.notFound" role="alert">
            <div class="state__icon" aria-hidden="true">{{ failure.notFound ? '?' : '!' }}</div>
            <div>
              <h3>{{ failure.notFound ? 'Quote not found' : 'Couldn’t load this quote' }}</h3>
              <p>{{ failure.message }}</p>
              @if (selectedId() !== null) {
                <div class="state__actions">
                  @if (failure.notFound) {
                    <button type="button" class="btn" (click)="refresh()">Refresh the list</button>
                  } @else {
                    <button type="button" class="btn" (click)="retryDetail()">Try again</button>
                  }
                  <button type="button" class="btn btn--ghost" (click)="closeDetail()">Close</button>
                </div>
              }
            </div>
          </div>
        }
      }
      @case ('loaded') {
        @if (detailQuote(); as quote) {
          <article class="detail" [style.--hue]="avatarHue(quote.author)">
            <span class="detail__mark" aria-hidden="true">“</span>
            <blockquote class="detail__text">{{ quote.text }}</blockquote>
            <footer class="detail__footer">
              <span class="avatar avatar--lg" aria-hidden="true">{{ initials(quote.author) }}</span>
              <span class="detail__meta">
                <strong>{{ quote.author }}</strong>
                @if (quote.createdAt) {
                  <span>{{ quote.createdAt | date: 'medium' }}</span>
                }
              </span>
              <span class="quote-row__id">#{{ quote.id }}</span>
            </footer>
            <p class="detail__source">Fetched from <code>GET /api/quotes/{{ quote.id }}</code></p>
            <button type="button" class="btn btn--ghost" (click)="closeDetail()">Close</button>
          </article>
        }
      }
    }
  </section>
</main>
```

### `services/quote.service.ts`: `GET /api/quotes` and `GET /api/quotes/{id}`, runtime contract check

```ts
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';

import { Quote, QuotesPage } from '../models/quote.model';

/**
 * Relative URL on purpose: `ng serve` proxies /api to the running Quotes API
 * (proxy.auto.mjs; the Week-1 API is http://localhost:5235). The API has no
 * CORS policy, so calling :5235 directly from :4200 would be blocked.
 */
export const QUOTES_API_URL = '/api/quotes';

/** Thrown when the API answers 200 with a body this app can't read. */
export class UnexpectedResponseShapeError extends Error {
  constructor(detail: string) {
    super(detail);
    this.name = 'UnexpectedResponseShapeError';
  }
}

@Injectable({ providedIn: 'root' })
export class QuoteService {
  private readonly http = inject(HttpClient);

  /** GET /api/quotes?page={page}&size={size} (list). */
  getQuotes(page: number, size: number): Observable<QuotesPage> {
    const params = new HttpParams().set('page', page).set('size', size);
    // http.get<T> is only a compile-time cast, so the body is checked at runtime:
    // a contract change fails loudly instead of rendering an empty or blank list.
    return this.http
      .get<unknown>(QUOTES_API_URL, { params })
      .pipe(map((body) => toQuotesPage(body, page, size)));
  }

  /** GET /api/quotes/{id} (detail). */
  getQuote(id: number): Observable<Quote> {
    return this.http
      .get<unknown>(`${QUOTES_API_URL}/${id}`)
      .pipe(map((body) => toQuote(body, `quote ${id}`)));
  }
}

/**
 * Accepts both list shapes used across the repo:
 *  - Week-1 paged envelope (days 1-7): { page, size, totalCount, totalPages, items[] }
 *  - plain array (day-11, day-12):     [ { id, author, text, createdAt, ownerId } ]
 */
export function toQuotesPage(body: unknown, page: number, size: number): QuotesPage {
  if (Array.isArray(body)) {
    return {
      items: body.map((raw, index) => toQuote(raw, `quote #${index + 1}`)),
      page,
      size,
      totalCount: null,
      totalPages: null,
      source: 'list',
    };
  }

  if (isRecord(body) && Array.isArray(body['items']) && typeof body['totalCount'] === 'number') {
    const items = body['items'].map((raw, index) => toQuote(raw, `quote #${index + 1}`));
    return {
      items,
      page: typeof body['page'] === 'number' ? body['page'] : page,
      size: typeof body['size'] === 'number' ? body['size'] : size,
      totalCount: body['totalCount'],
      totalPages:
        typeof body['totalPages'] === 'number' ? body['totalPages'] : Math.ceil(body['totalCount'] / size),
      source: 'paged',
    };
  }

  throw new UnexpectedResponseShapeError(
    `expected a paged object { items[], totalCount } or a list of quotes, but received ${describeBody(body)}.`,
  );
}

/** Checks one QuoteResponse: id (number), author (string), text (string). */
export function toQuote(raw: unknown, label: string): Quote {
  if (
    !isRecord(raw) ||
    typeof raw['id'] !== 'number' ||
    typeof raw['author'] !== 'string' ||
    typeof raw['text'] !== 'string'
  ) {
    throw new UnexpectedResponseShapeError(
      `${label} is missing id (number), author (string) or text (string): ${JSON.stringify(raw)}`,
    );
  }
  return {
    id: raw['id'],
    author: raw['author'],
    text: raw['text'],
    createdAt: typeof raw['createdAt'] === 'string' ? raw['createdAt'] : undefined,
  };
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function describeBody(body: unknown): string {
  if (body === null || body === undefined || body === '') return 'an empty body';
  if (typeof body !== 'object') return `a ${typeof body}`;
  const keys = Object.keys(body);
  return keys.length ? `an object with keys { ${keys.join(', ')} }` : 'an empty object {}';
}
```

### `models/quote.model.ts`: typed model (`Quote`, `PagedQuotesResponse`, `RemoteData<T>`)

```ts
/**
 * Week-1 Quotes API contract (day-5/piece-6/QuotesApi/Contracts):
 *
 *   GET /api/quotes?page={page}&size={size}  -> PagedQuotesResponse   (page >= 1, size 1..100, else 400)
 *   GET /api/quotes/{id}                     -> QuoteResponse         (404, empty body, if missing or soft-deleted;
 *                                                                      400 problem+json if id <= 0)
 *
 *   record QuoteResponse(int Id, string Author, string Text);
 *   record PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items);
 *
 * ASP.NET Core serialises these as camelCase JSON.
 */

/** QuoteResponse. Day-11/12 APIs also send createdAt; Week-1 does not, so it is optional. */
export interface Quote {
  id: number;
  author: string;
  text: string;
  createdAt?: string;
}

/** PagedQuotesResponse, exactly as GET /api/quotes returns it. */
export interface PagedQuotesResponse {
  page: number;
  size: number;
  totalCount: number;
  totalPages: number;
  items: Quote[];
}

/** Which response shape the running API used for the list. */
export type QuotesSource = 'paged' | 'list';

/** What the service hands to the component for one page of the list. */
export interface QuotesPage {
  items: Quote[];
  page: number;
  size: number;
  /** Total across all pages for 'paged'; null for 'list' APIs (day-11/12), which send no total. */
  totalCount: number | null;
  /** Known for 'paged'; null for 'list' (the UI then enables Next while a full page comes back). */
  totalPages: number | null;
  source: QuotesSource;
}

/**
 * Loading / error / data for one request, as ONE signal value.
 * A discriminated union, so the template can't show data next to an error,
 * or an old error next to new data.
 */
export type RemoteData<T> =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'error'; message: string; notFound: boolean }
  | { status: 'loaded'; data: T };
```

---

## (3) Verification log

**Setup:** I ran the Week-1 API (`dotnet run`, SQL Express, :5235) and the app (`ng serve` with the `/api` → :5235 proxy). I drove headless Chrome against both, and wrote 18 Vitest tests.
**Result:** `ng test` passes **18/18**. `ng build` succeeds with no warnings (183 kB initial, 53 kB transfer). A search for `any` in `src/app` finds nothing.

### States and edges I exercised

| State / edge | How | What I saw |
|---|---|---|
| **Loading** (list) | Test, plus a live first paint | Skeleton rows; `role="status"` says "Loading quotes…"; Refresh is disabled |
| **Loading** (detail) | Test: click a row | "Loading quote #5…" skeleton in the detail pane |
| **Data** (list) | Live: `GET /api/quotes?page=1&size=5` | "7 total", 5 rows (#2–#6), "Page 1 of 2" |
| **Data** (detail) | Live: clicked #5 | Detail shows "Dream, dream, dream…" by A. P. J. Abdul Kalam, "Fetched from GET /api/quotes/5"; the tab title becomes "#5 · A. P. J. Abdul Kalam — Quotes Dashboard" (`effect()`) |
| Paging | Live: Next | Page 2 of 2 → #7 Ada Lovelace, #8 Prashant; Next is disabled; **the detail for #5 stays open** |
| **Error** (list) | Live: stopped the API, reloaded | "Couldn't load quotes: The Quotes API is not responding…" with Try again; badge says Offline; no stale "7 total" |
| Error → recovery | Test: proxy 500, then Try again | List comes back |
| Error (detail) + retry | Test: real 500 problem+json | "returned 500 for quote #2" → Try again re-requests `/api/quotes/2` → loads |
| **Not found** | Live: opened id **1** | "Quote not found: Quote #1 was not found. It may have been deleted since the list loaded." with "Refresh the list" |
| 400 from the API | Test: id −3 | Shows the API's own message "ID must be greater than zero." |
| Bad input | Live: typed `abc` | Rejected client-side, **no request sent** (the API would answer 401 for `/api/quotes/abc`) |
| **Empty** | Test: `items: []` | "No quotes yet"; on page > 1, "No quotes on this page" plus "Back to page 1" |
| Search, no match (`@empty`) | Test | "No quotes on this page match "zzz"" + Clear search |
| **Race: detail A then B** | Test: `select(2)`, then `select(6)` before /2 answers | Request /2 is **cancelled**; #6 stays on screen. The callback also checks `selectedId() === id` |
| **Race: list page 1 then page 2** | Test: refresh page 1, then go to page 2 before it answers | Page-1 request cancelled; page 2 shown; the callback also checks `page() === page` |
| **Race: list ↔ detail interleave** | Test: detail in flight → list refresh → list answers → detail answers | Both land correctly: list and detail are **separate signals**, so neither can overwrite the other |

Not verified live: the races. The local API answers in milliseconds, so I tested them with `HttpTestingController`, which controls the response order exactly.

### Bugs / wrong assumptions I caught and made the agent fix

**1. (Main) A real 404 was reported as "the API has no endpoint".**
The agent reused piece-1's error mapper, which turned **any** 404 into *"The API has no /api/quotes endpoint (404). Is the proxy pointing at a Quotes API?"*. That was fine for the list. For the detail it is wrong. When I curled the real API, `GET /api/quotes/1` returned **404 with `Content-Length: 0`**: quote 1 exists in the table but is soft-deleted (`IsDeleted = 1`), and `GetQuoteById` returns `Results.NotFound()`. So a normal case (a quote deleted after the list loaded, or a stale id) would have told the user the API was broken.
**Fix:** `describeError(error, what)` now returns `{ message, notFound }`. A 404 becomes *"Quote #1 was not found. It may have been deleted since the list loaded."*, and the detail pane shows "Quote not found" with **Refresh the list** instead of a red error. A test pins it: the message must not contain "endpoint". I re-checked it live against :5235 (screenshot `piece2-4-not-found.png`).

**2. "Try again" on a failed detail did nothing.**
`select(id)` has a guard so that clicking the already-selected row doesn't refetch. The first version of `retryDetail()` set the state to `idle` and called `select(id)`. The guard saw the same id and a state that was not an error, so it returned early and no request went out. **Fix:** `select(id, force = true)` from retry. A test asserts that a second `GET /api/quotes/2` is made and renders.

**3. Non-numeric ids hit a different route.**
The API's route is `/{id:int}`. `GET /api/quotes/abc` doesn't match it, falls through to the fallback authorization policy, and returns **401**, so the UI would have said "refused access". **Fix:** the "Open quote #" box validates `Number.isInteger(id) && id >= 1` before calling the API. A test asserts that no request is sent.

Typing check: there is no `any` in `src/app`. Errors are `unknown` and narrowed with `instanceof`. Response bodies are `get<unknown>`, checked by `toQuote()` / `toQuotesPage()`. The 400 body is read through `'errors' in body` narrowing.

### What breaks if my Week-1 API contract changes

| Contract change | What the app does |
|---|---|
| `text` / `author` / `id` renamed or retyped (e.g. `text` → `content`) | A clear error: "quote 2 is missing id (number), author (string) or text (string): {…}". No blank card (tested) |
| `items` / `totalCount` renamed, or the envelope changes | A list error "expected a paged object { items[], totalCount } … but received an object with keys { data }" (tested) |
| List becomes a plain array (like my day-11/12 APIs) | Still works: "N on this page", and Next is enabled while full pages come back (tested) |
| `totalPages` removed | Works: computed from `totalCount / size` |
| `GET /api/quotes/{id}` 404 starts returning a ProblemDetails body | Still "not found" (it's keyed on the status) |
| Reads require auth (`AllowAnonymous` removed) | 401/403 → "The API refused access…". A login flow and token interceptor would be needed |
| `{id:int}` changes to GUID/string ids | `Quote.id: number`, `track quote.id`, the id box and the runtime check all reject it → a contract error. The model, the check and the input all have to change |
| Max `size` drops below 5 | Every list load returns 400 → the error shows the API's validation message |
| Port changes | Only the proxy config changes |

### Screenshots (live, against :5235)

`quotes-dashboard/src/app/Images/`: `piece2-1-list.png`, `piece2-2-detail.png`, `piece2-3-page2.png`, `piece2-4-not-found.png`, `piece2-5-api-down.png`.
