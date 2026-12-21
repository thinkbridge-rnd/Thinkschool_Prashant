# Day 13 — Signals + zoneless + standalone: exercise submission

Angular 21 standalone, zoneless **Quotes Dashboard** against my real Week-1 Quotes API (`day-5/piece-6/QuotesApi`).
Code: `day-13/piece-1/quotes-dashboard/`. The full write-up is in `day-13/piece-1/README.md`.

---

## (1) My brief to the agent

- **Real Week-1 API:** `GET /api/quotes?page=1&size=10`, which returns
  `{ page, size, totalCount, totalPages, items: [ { id, author, text } ] }`.
- **Goal:** a standalone component that derives a `computed()` (`filteredQuotes`) from two signals (`quotes` +
  `searchTerm`) and renders the list with `@for (…; track quote.id)`.

The brief, verbatim:

```markdown
# Day 13 — Angular 21 Signals + Zoneless + Standalone

Act as a senior Angular 21 developer.

Build a modern Angular 21 standalone frontend application that connects to my existing Week-1 ASP.NET Core Quotes API.

## 1. Backend API

My existing backend is the Quotes API built using ASP.NET Core.

Use this real endpoint:

GET http://localhost:5000/api/quotes?page=1&size=10

The quote item fields are:

- id: unique quote identifier
- author: quote author name
- text: quote content

Use the actual response structure returned by the API. Do not invent fields or assume the response is an array if the API returns a paginated object.

## 2. Architecture requirements

- Use Angular 21.
- Use standalone components only.
- Do not create AppModule or any NgModule.
- Use bootstrapApplication().
- Use inject() instead of constructor-based dependency injection.
- Use HttpClient to communicate with the backend.
- Keep API communication inside a separate QuoteService.
- Define a Quote interface in a separate model file.

## 3. Signals requirements

Inside the Quotes component:

- Create a quotes signal to store API data.
- Create a searchTerm signal to store the search input.
- Create a computed() value named filteredQuotes.
- filteredQuotes must depend on BOTH quotes and searchTerm.
- Filter quotes by author or quote text.
- Use effect() for a meaningful side effect, such as logging search changes. Do not use effect() to calculate derived state.

## 4. Template requirements

Use Angular's new control-flow syntax:

- @if for loading and error states.
- @for for rendering quotes.
- track quote.id for list tracking.
- @empty for an empty list.
- @switch for displaying different application states.

Do not use *ngIf, *ngFor or *ngSwitch.

## 5. Zoneless requirements

Angular 21 is zoneless by default.

- Do not introduce NgModule architecture.
- Do not explicitly enable Zone-based change detection.
- Ensure UI updates are driven by Angular-supported notifications, especially signals.
- Avoid unnecessary Zone.js configuration.

## 6. Application functionality

Build a simple, responsive Quotes Dashboard with:

- Page heading: Quotes Dashboard.
- Search input.
- Total quotes count.
- Quotes displayed in individual cards.
- Loading indicator.
- Error message.
- Empty-state message.
- Refresh button.

The total count and filtered list should update correctly when signals change.

## 7. Code quality

- Use TypeScript interfaces.
- Keep components and services separated.
- Handle HTTP errors.
- Use readable variable and function names.
- Avoid unnecessary dependencies.
- Do not use hardcoded quote data as the actual API data.
- Configure the correct API base URL.
- Keep the implementation simple and maintainable.

## 8. Verification

After implementation:

1. Show all generated files.
2. Explain the purpose of each file.
3. Explain how signals, computed(), effect(), inject() and zoneless work in this implementation.
4. Run the Angular build.
5. Identify any assumptions about the backend contract.
6. Show me the complete code changes so I can review the diff.

Do not claim that the application works against the backend unless you have actually tested the API integration.
```

---

## (2) The agent's output (verbatim)

The agent scaffolded with `ng new quotes-dashboard` (Angular CLI 21.2: standalone, zoneless, Vitest), then generated
the files below. Each is the exact current file content, after the fixes from the verification log.

### `src/app/quotes/quotes.component.ts`

The standalone component: signals, `computed()`, `effect()`, `inject()`.

```ts
import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Subscription } from 'rxjs';

import { Quote, QuotesSource } from '../models/quote.model';
import { QuoteService, UnexpectedResponseShapeError } from '../services/quote.service';

type LoadStatus = 'loading' | 'error' | 'loaded';

const PAGE = 1;
const PAGE_SIZE = 10;

export interface AuthorChip {
  name: string;
  count: number;
}

@Component({
  selector: 'app-quotes',
  imports: [DatePipe],
  templateUrl: './quotes.component.html',
  styleUrl: './quotes.component.css',
})
export class QuotesComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly destroyRef = inject(DestroyRef);
  private loadSubscription?: Subscription;

  // --- writable signals: the source state ---
  readonly quotes = signal<Quote[]>([]);
  readonly searchTerm = signal('');
  readonly totalCount = signal(0);
  readonly totalIsExact = signal(true);
  readonly source = signal<QuotesSource | null>(null);
  readonly status = signal<LoadStatus>('loading');
  readonly errorMessage = signal('');

  /** Placeholder cards shown while loading. */
  readonly skeletons = Array.from({ length: 6 }, (_, index) => index);

  // --- derived state: computed() depends on BOTH quotes and searchTerm ---
  readonly filteredQuotes = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const quotes = this.quotes();
    if (!term) {
      return quotes;
    }
    return quotes.filter(
      (quote) =>
        quote.author.toLowerCase().includes(term) || quote.text.toLowerCase().includes(term),
    );
  });

  /** Unique authors on this page, most quotes first: used for the filter chips. */
  readonly authors = computed<AuthorChip[]>(() => {
    const counts = new Map<string, number>();
    for (const quote of this.quotes()) {
      counts.set(quote.author, (counts.get(quote.author) ?? 0) + 1);
    }
    return [...counts]
      .map(([name, count]) => ({ name, count }))
      .sort((a, b) => b.count - a.count || a.name.localeCompare(b.name));
  });

  readonly isLoading = computed(() => this.status() === 'loading');

  readonly sourceLabel = computed(() => {
    switch (this.source()) {
      case 'paged':
        return 'Paged API · days 1–7';
      case 'list':
        return 'List API · days 11–12';
      default:
        return 'Connecting…';
    }
  });

  constructor() {
    // effect() is for side effects only (logging), never for deriving state.
    effect(() => {
      const term = this.searchTerm().trim();
      const matches = this.filteredQuotes().length;
      if (this.status() === 'loaded') {
        console.info(
          `[QuotesDashboard] search "${term}" -> ${matches} of ${this.quotes().length} quotes on this page`,
        );
      }
    });

    this.destroyRef.onDestroy(() => this.loadSubscription?.unsubscribe());
    this.loadQuotes();
  }

  onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }

  clearSearch(): void {
    this.searchTerm.set('');
  }

  /** Clicking a chip filters by that author; clicking the active chip clears the filter. */
  toggleAuthor(name: string): void {
    this.searchTerm.update((current) => (current === name ? '' : name));
  }

  loadQuotes(): void {
    // Cancel an in-flight request so a slow older response can't overwrite a newer one.
    this.loadSubscription?.unsubscribe();
    this.status.set('loading');
    this.errorMessage.set('');

    this.loadSubscription = this.quoteService.getQuotes(PAGE, PAGE_SIZE).subscribe({
      next: (page) => {
        this.quotes.set(page.items);
        this.totalCount.set(page.totalCount);
        this.totalIsExact.set(page.totalIsExact);
        this.source.set(page.source);
        this.status.set('loaded');
      },
      error: (error: unknown) => {
        this.errorMessage.set(describeError(error));
        this.source.set(null);
        this.status.set('error');
      },
    });
  }

  initials(name: string): string {
    const parts = name.replace(/\./g, ' ').split(/\s+/).filter(Boolean);
    const letters = parts.length > 1 ? parts[0][0] + parts[parts.length - 1][0] : (parts[0] ?? '?').slice(0, 2);
    return letters.toUpperCase();
  }

  /** Stable colour per author, so the same author always gets the same avatar. */
  avatarHue(name: string): number {
    let hash = 0;
    for (const char of name) {
      hash = (hash * 31 + char.charCodeAt(0)) % 360;
    }
    return hash;
  }
}

function describeError(error: unknown): string {
  if (error instanceof UnexpectedResponseShapeError) {
    return `The API answered, but in a format this dashboard can't read: ${error.message}`;
  }
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return 'Cannot reach the Quotes API. Start the API first, then restart npm start (it picks the API port when it starts; the terminal shows [proxy] /api -> …).';
    }
    if (error.status === 400) {
      return 'The API rejected the request (400 validation error). Check the page/size parameters.';
    }
    if (error.status === 401 || error.status === 403) {
      return `The API refused access (${error.status}). This task's GET /api/quotes requires sign-in.`;
    }
    if (error.status === 404) {
      return 'The API has no /api/quotes endpoint (404). Is the proxy pointing at a Quotes API?';
    }
    // Backend down behind the dev proxy: verified it answers 500 text/plain (not 502/504).
    // A real ASP.NET Core 500 comes back as application/problem+json, so tell them apart.
    const contentType = error.headers?.get('Content-Type') ?? '';
    const fromProxy = !contentType.includes('json');
    if (error.status === 502 || error.status === 504 || (error.status === 500 && fromProxy)) {
      return 'The Quotes API is not responding. Start the API first, then restart npm start (it picks the API port when it starts; the terminal shows [proxy] /api -> …).';
    }
    return `The Quotes API returned ${error.status} ${error.statusText}.`;
  }
  return 'Something went wrong while loading quotes.';
}
```

### `src/app/quotes/quotes.component.html`

Its template: `@switch` / `@if` / `@for … track quote.id` / `@empty`.

```html
<header class="hero">
  <div class="hero__inner">
    <div class="hero__text">
      <p class="eyebrow">Angular 21 · signals · zoneless</p>
      <h1>Quotes Dashboard</h1>
      <p class="hero__subtitle">
        Live from your Quotes API
        <span class="source-badge" [class.source-badge--error]="status() === 'error'">
          <span class="source-badge__dot" aria-hidden="true"></span>
          @switch (status()) {
            @case ('error') { Offline }
            @default { {{ sourceLabel() }} }
          }
        </span>
      </p>
    </div>

    <button type="button" class="btn btn--light" (click)="loadQuotes()" [disabled]="isLoading()">
      <svg class="btn__icon" [class.btn__icon--spin]="isLoading()" viewBox="0 0 24 24" aria-hidden="true">
        <path d="M20 12a8 8 0 1 1-2.34-5.66M20 4v5h-5" />
      </svg>
      @if (isLoading()) {
        Loading…
      } @else {
        Refresh
      }
    </button>
  </div>
</header>

<main class="content">
  @if (status() === 'loaded') {
    <section class="stats counts" aria-live="polite">
      <div class="stat">
        <span class="stat__label">{{ totalIsExact() ? 'Total quotes' : 'Quotes loaded' }}</span>
        <strong class="stat__value">{{ totalCount() }}</strong>
        <span class="stat__hint">{{ totalIsExact() ? 'across all pages' : 'this API sends no total' }}</span>
      </div>
      <div class="stat">
        <span class="stat__label">Showing</span>
        <strong class="stat__value">{{ filteredQuotes().length }}</strong>
        <span class="stat__hint">of {{ quotes().length }} on this page</span>
      </div>
      <div class="stat">
        <span class="stat__label">Authors</span>
        <strong class="stat__value">{{ authors().length }}</strong>
        <span class="stat__hint">on this page</span>
      </div>
    </section>
  }

  <div class="search">
    <svg class="search__icon" viewBox="0 0 24 24" aria-hidden="true">
      <circle cx="11" cy="11" r="7" />
      <path d="m20 20-3.5-3.5" />
    </svg>
    <label class="visually-hidden" for="quote-search">Search quotes by author or text</label>
    <input
      id="quote-search"
      type="search"
      placeholder="Search by author or text…"
      autocomplete="off"
      [value]="searchTerm()"
      (input)="onSearch($event)"
    />
    @if (searchTerm()) {
      <button type="button" class="search__clear" (click)="clearSearch()" aria-label="Clear search">×</button>
    }
  </div>

  @if (status() === 'loaded' && authors().length > 1) {
    <div class="chips" role="group" aria-label="Filter by author">
      @for (author of authors(); track author.name) {
        <button
          type="button"
          class="chip"
          [class.chip--active]="searchTerm() === author.name"
          [attr.aria-pressed]="searchTerm() === author.name"
          (click)="toggleAuthor(author.name)"
        >
          {{ author.name }} <span class="chip__count">{{ author.count }}</span>
        </button>
      }
    </div>
  }

  @switch (status()) {
    @case ('loading') {
      <p class="visually-hidden" role="status">Loading quotes…</p>
      <ul class="quote-grid" aria-hidden="true">
        @for (n of skeletons; track n) {
          <li class="skeleton">
            <span class="skeleton__line"></span>
            <span class="skeleton__line"></span>
            <span class="skeleton__line skeleton__line--short"></span>
          </li>
        }
      </ul>
    }
    @case ('error') {
      <div class="state state--error" role="alert">
        <div class="state__icon" aria-hidden="true">!</div>
        <div>
          <h2>Couldn’t load quotes</h2>
          <p>{{ errorMessage() }}</p>
          <button type="button" class="btn" (click)="loadQuotes()">Try again</button>
        </div>
      </div>
    }
    @case ('loaded') {
      @if (quotes().length === 0) {
        <div class="state state--empty">
          <div class="state__icon" aria-hidden="true">“</div>
          <div>
            <h2>No quotes yet</h2>
            <p>The API is up but has no quotes. Add one through the API and press Refresh.</p>
          </div>
        </div>
      } @else {
        <ul class="quote-grid">
          @for (quote of filteredQuotes(); track quote.id) {
            <li class="quote-card" [style.--hue]="avatarHue(quote.author)">
              <span class="quote-card__mark" aria-hidden="true">“</span>
              <blockquote>{{ quote.text }}</blockquote>
              <footer class="quote-card__footer">
                <span class="avatar" aria-hidden="true">{{ initials(quote.author) }}</span>
                <span class="quote-card__meta">
                  <span class="quote-card__author">{{ quote.author }}</span>
                  @if (quote.createdAt) {
                    <span class="quote-card__date">{{ quote.createdAt | date: 'mediumDate' }}</span>
                  }
                </span>
                <span class="quote-card__id">#{{ quote.id }}</span>
              </footer>
            </li>
          } @empty {
            <li class="state state--empty state--inline">
              <div class="state__icon" aria-hidden="true">?</div>
              <div>
                <h2>No quotes match “{{ searchTerm() }}”</h2>
                <p>Try another author or word.</p>
                <button type="button" class="btn" (click)="clearSearch()">Clear search</button>
              </div>
            </li>
          }
        </ul>
      }
    }
  }
</main>
```

### `src/app/services/quote.service.ts`

`QuoteService`: `inject(HttpClient)`, `GET /api/quotes`, runtime contract check.

```ts
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';

import { Quote, QuotesPage } from '../models/quote.model';

/**
 * Relative URL on purpose: `ng serve` proxies /api to whichever Quotes API you
 * started (proxy.conf.json = Week-1 on :5235, proxy.5158.json, proxy.5159.json;
 * see the start:* scripts in package.json). The APIs have no CORS policy, so
 * calling http://localhost:<port> directly from http://localhost:4200 would be
 * blocked by the browser.
 */
export const QUOTES_API_URL = '/api/quotes';

/** Thrown when the API answers 200 with a body this dashboard can't read. */
export class UnexpectedResponseShapeError extends Error {
  constructor(detail: string) {
    super(detail);
    this.name = 'UnexpectedResponseShapeError';
  }
}

@Injectable({ providedIn: 'root' })
export class QuoteService {
  private readonly http = inject(HttpClient);

  /** GET /api/quotes?page={page}&size={size}. Every task's API accepts page >= 1 and size 1..100. */
  getQuotes(page = 1, size = 10): Observable<QuotesPage> {
    const params = new HttpParams().set('page', page).set('size', size);
    // http.get<T> is only a type cast, so check the body at runtime: a contract
    // change then fails loudly instead of rendering as an empty or blank list.
    return this.http
      .get<unknown>(QUOTES_API_URL, { params })
      .pipe(map((body) => toQuotesPage(body)));
  }
}

/**
 * Accepts both shapes used across the repo:
 *  - Week-1 paged envelope (days 1-7): { page, size, totalCount, totalPages, items[] }
 *  - plain array (day-11, day-12):     [ { id, author, text, createdAt, ownerId } ]
 */
export function toQuotesPage(body: unknown): QuotesPage {
  if (Array.isArray(body)) {
    const items = body.map(toQuote);
    return { items, totalCount: items.length, totalIsExact: false, source: 'list' };
  }

  const envelope = body as { items?: unknown; totalCount?: unknown } | null;
  if (envelope && Array.isArray(envelope.items) && typeof envelope.totalCount === 'number') {
    return {
      items: envelope.items.map(toQuote),
      totalCount: envelope.totalCount,
      totalIsExact: true,
      source: 'paged',
    };
  }

  throw new UnexpectedResponseShapeError(
    'expected a paged object { items[], totalCount } or a list of quotes, but received ' +
      describeBody(body) +
      '.',
  );
}

function toQuote(raw: unknown, index: number): Quote {
  const item = raw as Record<string, unknown> | null;
  // Some versions could send author as an object ({ name }) instead of a string.
  const author =
    typeof item?.['author'] === 'string'
      ? item['author']
      : (item?.['author'] as { name?: unknown } | undefined)?.name;

  if (!item || typeof item['id'] !== 'number' || typeof author !== 'string' || typeof item['text'] !== 'string') {
    throw new UnexpectedResponseShapeError(
      `quote #${index + 1} is missing id (number), author (string) or text (string): ${JSON.stringify(raw)}`,
    );
  }

  return {
    id: item['id'],
    author,
    text: item['text'],
    createdAt: typeof item['createdAt'] === 'string' ? item['createdAt'] : undefined,
  };
}

function describeBody(body: unknown): string {
  if (body === null || body === undefined || body === '') return 'an empty body';
  if (typeof body !== 'object') return `a ${typeof body}`;
  const keys = Object.keys(body);
  return keys.length ? `an object with keys { ${keys.join(', ')} }` : 'an empty object {}';
}
```

### `src/app/models/quote.model.ts`

Interfaces mirroring the C# `QuoteResponse` / `PagedQuotesResponse`.

```ts
/**
 * One quote as the dashboard uses it.
 * Every Quotes API in this repo sends at least { id, author, text } (camelCase).
 * Day-11/12 also send createdAt (and ownerId, which the UI ignores).
 */
export interface Quote {
  id: number;
  author: string;
  text: string;
  createdAt?: string;
}

/**
 * Week-1 wire shape (days 1-7), QuotesApi.Contracts.PagedQuotesResponse:
 *   record PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items);
 */
export interface PagedQuotesResponse {
  page: number;
  size: number;
  totalCount: number;
  totalPages: number;
  items: Quote[];
}

/** Which response shape the running API used. */
export type QuotesSource = 'paged' | 'list';

/** What the service hands to the component, whatever API is running. */
export interface QuotesPage {
  items: Quote[];
  /** Total across all pages for 'paged'; only this page's count for 'list'. */
  totalCount: number;
  /** false for 'list' APIs (day-11/12): they send no total, so totalCount = items.length. */
  totalIsExact: boolean;
  source: QuotesSource;
}
```

### `src/app/app.config.ts`

Config: `provideHttpClient(withFetch())`; no zone provider, so the app is zoneless.

```ts
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withFetch } from '@angular/common/http';

// Angular 21 is zoneless by default: no zone.js polyfill and no
// provideZoneChangeDetection(). Change detection is scheduled by signal
// writes, template event listeners, and markForCheck()/AsyncPipe.
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(withFetch()),
  ],
};
```

### `src/main.ts`

`bootstrapApplication`: no `AppModule`.

```ts
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

bootstrapApplication(App, appConfig)
  .catch((err) => console.error(err));
```

### `src/app/app.ts`

Root standalone component.

```ts
import { Component } from '@angular/core';

import { QuotesComponent } from './quotes/quotes.component';

@Component({
  selector: 'app-root',
  imports: [QuotesComponent],
  template: '<app-quotes />',
})
export class App {}
```

### `proxy.auto.mjs`

Dev-server proxy config: `/api` → the running Quotes API (the API has no CORS).

```js
// Dev-server proxy that finds whichever Quotes API is running, so `npm start`
// works with any task's API without editing files.
//
// When `ng serve` starts, it probes the known ports and forwards /api to the
// first one that answers. Override with an env var, e.g. in PowerShell:
//   $env:QUOTES_API_PORT = '5159'; npm start
//
// Start the API BEFORE `npm start`: the port is chosen once, at startup.

const candidates = [
  { port: 5235, name: 'Week-1 Quotes API (days 1-7)' },
  { port: 5159, name: 'day-11/Task-2 or day-12 Quotes API' },
  { port: 5158, name: 'day-11/Task-1 Quotes API' },
];

async function isListening(port) {
  try {
    // Any HTTP answer (200, 401, 404...) means a server is listening there.
    await fetch(`http://localhost:${port}/api/quotes?page=1&size=1`, {
      signal: AbortSignal.timeout(1500),
    });
    return true;
  } catch {
    return false;
  }
}

async function pickTarget() {
  const forced = process.env.QUOTES_API_PORT;
  if (forced) {
    return { port: Number(forced), name: 'QUOTES_API_PORT override' };
  }
  for (const candidate of candidates) {
    if (await isListening(candidate.port)) {
      return candidate;
    }
  }
  return null;
}

const picked = await pickTarget();
const target = `http://localhost:${picked?.port ?? 5235}`;

if (picked) {
  console.log(`\n[proxy] /api -> ${target}  (${picked.name})\n`);
} else {
  console.warn(
    `\n[proxy] No Quotes API found on ports ${candidates.map((c) => c.port).join(', ')}.` +
      `\n[proxy] Defaulting to ${target}. Start an API, then restart npm start.\n`,
  );
}

export default {
  '/api': {
    target,
    secure: false,
    changeOrigin: true,
  },
};
```

Not inlined: `quotes.component.css` (design only) and `quotes.component.spec.ts` (16 tests). Both are in the repo.

---

## (3) Verification log

I ran the real API (`day-5/piece-6`, SQL Express, port 5235) and the app, checked it in a real browser
(headless Chrome and manual use), and added 16 Vitest tests. Build and tests are green: **16/16 pass**, and
`ng build` has no warnings and no zone.js.

### States and edges I actually exercised

| State / edge | How | Result |
|---|---|---|
| Real contract | `curl :5235/api/quotes?page=1&size=10` | `{page:1,size:10,totalCount:7,totalPages:1,items:[{id,author,text}…]}`, so the code reads `items` / `totalCount` |
| Loaded | Browser against the live API | Total quotes 7, 7 cards (Seneca, Grace Hopper, Ada Lovelace…) |
| `computed()` when **`searchTerm`** changes | Typed `seneca`; then `Sample quote 9 by author 1` (day-12 API) | Showing 3 of 7; then Showing **1 of 10** |
| `computed()` when **`quotes`** changes | Test: term fixed at `hopper`, then `quotes.set([...])` adds a 2nd Hopper | `filteredQuotes` goes from `[2]` to `[2, 4]` without touching `searchTerm` |
| No match (`@empty`) | Typed `zzz` | "No quotes match "zzz"" + Clear search |
| Empty list | Test: API returns `items: []` | "No quotes yet" (not a blank page) |
| Loading | Refresh | Skeleton cards; button disabled while loading |
| API down, then recovery | Stopped the API → Refresh → restarted → Try again | "The Quotes API is not responding…", then the quotes return |
| Validation edge | `curl …?size=0` | 400 `{"errors":{"size":["Size must be between 1 and 100."]}}` |
| `effect()` | DevTools console while typing | `[QuotesDashboard] search "seneca" -> 3 of 7 quotes on this page` (logging only, no state writes) |
| Refresh during a load | Test | The earlier request is cancelled, so a stale response can't win |
| Review checks | Searched the code for `NgModule`, `constructor(private`, `*ngIf`, `*ngFor`, `zone` | None found: standalone, `inject()`, `@for … track quote.id`, zoneless |

### Bug / wrong assumption I caught and made the agent fix

**Main one: the response shape was trusted blindly, so a real contract mismatch showed as "No quotes yet".**
The agent read `response.items ?? []`. When I pointed the app at my day-12 Quotes API (port 5159), the page said
*"No quotes yet · Total quotes: 0"* even though the API had returned 10 quotes. Day-12's `GET /api/quotes` returns
a **plain array** `[{ id, author, text, createdAt, ownerId }]`, not the Week-1 `{ items, totalCount }` envelope.
`http.get<T>()` is only a type cast, so `items` was `undefined` and `?? []` hid the bug behind a believable empty
state.

**Fix I had the agent make:** `toQuotesPage()` in `QuoteService` validates the body at runtime. It accepts the
Week-1 envelope or a plain list, checks every quote has `id` (number), `author` and `text` (strings), and
otherwise throws `UnexpectedResponseShapeError`. The UI then shows *"The API answered, but in a format this
dashboard can't read: …"*. This is covered by tests (a plain array, `{}`, and `text` renamed to `content`) and was
re-checked live against both APIs.

Other wrong assumptions caught and fixed:

1. **Port:** the brief said `localhost:5000`, but the real API is on **5235** (`launchSettings.json`).
2. **CORS:** the API has no CORS policy, so a browser on `:4200` can't call `:5235`. Fixed with an Angular dev
   proxy and a relative `/api/quotes` URL, leaving the API unchanged.
3. **Error mapping:** the agent assumed the dev proxy returns 502/504 when the API is down. It actually returns
   **500 text/plain**, so the UI blamed the API. Now a non-JSON 500 means "not responding".
4. **Stale total:** after a failed Refresh the page still showed "Total quotes: 7" next to the error. The counts
   now render only inside `@if (status() === 'loaded')`.

### What would break if my API contract changed

| Change | Effect |
|---|---|
| `items` / `totalCount` renamed, or another shape | A clear "format this dashboard can't read" error (previously: a silent "No quotes yet") |
| `id`, `author` or `text` renamed | A clear error naming the bad quote (previously: blank cards) |
| `id` not unique or not stable | `track quote.id` breaks: wrong DOM reuse, and Angular warns about duplicate keys |
| `GET /api/quotes` requires auth | 401/403 → "The API refused access" (a login flow and token interceptor would be needed) |
| `size` limit below 10 | 400 on every load → validation error shown |
| Port changes | Only the proxy config changes; no app code |

**Not verified:** a real 500 from the live API (unit test only), and pages beyond page 1 (search filters the 10
loaded quotes, labelled "on this page").

### What zoneless changes about change detection

There is no zone.js, so Angular no longer re-checks the whole tree after every `setTimeout`, Promise or XHR.
It re-renders only when **notified**: a signal read by a template changes (e.g. `quotes.set(...)` in the HTTP
callback), a template event fires (`(input)`, `(click)`), or `markForCheck()` / `AsyncPipe` runs. That's why
every piece of view state here is a signal. Assigning a plain field inside `subscribe()` would leave the screen
stale.
