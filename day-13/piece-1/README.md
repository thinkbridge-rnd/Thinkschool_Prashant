# Day 13 · Piece 1 — Signals + zoneless + standalone

> **Angular 21 is signals-first and zoneless.** For this task I directed the agent (Claude Code) to build a
> standalone Angular 21 app against my real Week-1 Quotes API. I then verified and defended it: I read the
> diff like a junior's first PR, exercised the states and edges, and fixed what was wrong.

> 📋 **Paste-ready exercise answer** (brief, agent output verbatim, short verification log): [`SUBMISSION.md`](SUBMISSION.md)

The app lives in [`quotes-dashboard/`](quotes-dashboard/). It reads `GET /api/quotes` from the Week-1 Quotes API
(`day-5/piece-6/QuotesApi`) and also works with the later day-11 / day-12 Quotes APIs.

![Quotes Dashboard](quotes-dashboard/src/app/Images/image1.png)

## Contents

- [The task](#the-task)
- [What this builds](#what-this-builds)
- [Screenshots](#screenshots)
- [Part 1 — My brief to the agent](#part-1--my-brief-to-the-agent)
- [Part 2 — The agent's output (verbatim)](#part-2--the-agents-output-verbatim)
- [Part 3 — Verification log](#part-3--verification-log)
- [The real API contract](#the-real-api-contract)
- [Tech stack and versions](#tech-stack-and-versions)
- [What to download and install](#what-to-download-and-install)
- [First-time setup](#first-time-setup)
- [How to run it](#how-to-run-it)
- [All concepts used](#all-concepts-used)
- [Concepts explained](#concepts-explained)
- [Project structure](#project-structure)
- [Commit and PR (manual)](#commit-and-pr-manual)

---

## The task

**Day 13 — Signals + zoneless + standalone.** Brief the agent to scaffold a standalone Angular app (no NgModules)
against the real Week-1 API, using:

- `signal()` / `computed()` / `effect()` for state;
- the new control flow: `@if` / `@for` / `@switch`;
- `inject()` instead of constructor injection.

Then verify and defend it: exercise the states and edges, show the verification, and be able to explain what
zoneless changes about change detection.

**Exercise: submit three things:**

| # | Required | Where it is in this README |
|---|---|---|
| 1 | The brief to the agent, naming the real Week-1 API (actual endpoint + field names). The goal is a standalone component that derives a computed value from two signals and renders a list with `@for` (with `track`). | [Part 1](#part-1--my-brief-to-the-agent) |
| 2 | The agent's output verbatim: the standalone component plus any service/config it generated | [Part 2](#part-2--the-agents-output-verbatim) |
| 3 | A short verification log: states/edges exercised, one concrete bug or wrong assumption caught and fixed, and what breaks if the API contract changes | [Part 3](#part-3--verification-log) |

### How each requirement is met

| Requirement | How it is met | Where |
|---|---|---|
| Standalone, no NgModule | `bootstrapApplication(App, appConfig)`; components list their own `imports`; there is no `@NgModule` anywhere | `main.ts`, `app.ts`, `quotes.component.ts` |
| Zoneless | No `zone.js` in `package.json`, no polyfill, no `provideZoneChangeDetection()`; all view state lives in signals | `app.config.ts`, `package.json` |
| `signal()` | `quotes`, `searchTerm`, `totalCount`, `totalIsExact`, `source`, `status`, `errorMessage` | `quotes.component.ts` |
| `computed()` from **two** signals | `filteredQuotes` = `quotes` × `searchTerm` (plus `authors`, `isLoading`, `sourceLabel`) | `quotes.component.ts` |
| `effect()` for a side effect only | Logs `search "x" -> n of m quotes`; never writes state | `quotes.component.ts` |
| `inject()` over constructor DI | `inject(HttpClient)`, `inject(QuoteService)`, `inject(DestroyRef)` | service + component |
| `@for` with `track` | `@for (quote of filteredQuotes(); track quote.id)`, with `@empty` | `quotes.component.html` |
| `@if` / `@switch` | `@switch (status())` for loading / error / loaded; `@if` for counts, chips, the empty list, the button label | `quotes.component.html` |
| Real Week-1 endpoint + fields | `GET /api/quotes?page=1&size=10` → `{ page, size, totalCount, totalPages, items[{ id, author, text }] }` | `quote.model.ts`, `quote.service.ts` |

---

## What this builds

| Skill | In this project |
|---|---|
| **Angular signals** | State is held in signals; derived values come from `computed()`; logging uses `effect()` |
| **Zoneless change detection** | No zone.js. The view updates because signals change or template events fire, not because zone.js patched `setTimeout` / XHR |
| **`@if` / `@for` / `@switch` + standalone** | Built-in control flow (no `*ngIf` / `*ngFor` / `CommonModule`), and standalone components (no `AppModule`) |

**Features of the Quotes Dashboard:**

- A header showing which kind of API it is connected to: *Paged API · days 1–7*, *List API · days 11–12*,
  or *Offline*.
- Stat tiles: total quotes, how many are showing, and how many authors.
- Search by author or text. **Author chips** filter by one author; click again to clear.
- Quote cards with an author avatar, a stable colour per author, the quote id, and the date (day-11/12 APIs).
- Loading skeletons, an error state with *Try again*, a "No quotes yet" state, and a "No quotes match" state (`@empty`).
- A Refresh button that cancels a request still in flight, so a stale response can't overwrite a newer one.

---

## Screenshots

The screenshots are in [`quotes-dashboard/src/app/Images/`](quotes-dashboard/src/app/Images/).

**The dashboard, loaded** (day-12 API, plain-list response): the badge says *List API · days 11–12*, the first tile
says *Quotes loaded 10 · this API sends no total*, and the cards show the author avatar, the quote id and the
`createdAt` date.

![Dashboard loaded](quotes-dashboard/src/app/Images/image1.png)

**Search, with `computed()` updating live.** Typing *Sample quote 9 by author 1* changes `searchTerm`, so
`filteredQuotes` re-computes: *Showing* drops to **1 of 10**, only card #9 remains, and the clear (×) button appears.

![Search filtering](quotes-dashboard/src/app/Images/image2.png)

---

## Part 1 — My brief to the agent

This is the brief exactly as I gave it. It names the real endpoint and fields (`id`, `author`, `text`) and the goal
(a `computed()` from two signals, and `@for` with `track`).

> **Note:** the brief says `http://localhost:5000`. That turned out to be wrong: the real API runs on **5235**.
> Catching this is part of the verification (see [Part 3](#part-3--verification-log), item 1).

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

## Part 2 — The agent's output (verbatim)

The agent scaffolded the app with `ng new quotes-dashboard` (Angular CLI 21.2, standalone, zoneless by default,
Vitest) and then wrote or changed the files below. Each block is the exact current file content. The `.css`
files (design only) and the spec file are linked rather than inlined.

| File | Purpose |
|---|---|
| [`src/main.ts`](quotes-dashboard/src/main.ts) | Starts the app with `bootstrapApplication`; no `AppModule` |
| [`src/app/app.config.ts`](quotes-dashboard/src/app/app.config.ts) | Providers: `HttpClient` with `fetch`; no zone provider, so the app is zoneless |
| [`src/app/app.ts`](quotes-dashboard/src/app/app.ts) | Root standalone component |
| [`src/app/models/quote.model.ts`](quotes-dashboard/src/app/models/quote.model.ts) | TypeScript interfaces mirroring the C# records |
| [`src/app/services/quote.service.ts`](quotes-dashboard/src/app/services/quote.service.ts) | `QuoteService`: the HTTP call and runtime shape checks |
| [`src/app/quotes/quotes.component.ts`](quotes-dashboard/src/app/quotes/quotes.component.ts) | The standalone component: signals, `computed`, `effect`, `inject` |
| [`src/app/quotes/quotes.component.html`](quotes-dashboard/src/app/quotes/quotes.component.html) | Template: `@switch` / `@if` / `@for … track` / `@empty` |
| [`src/app/quotes/quotes.component.css`](quotes-dashboard/src/app/quotes/quotes.component.css) | Dashboard design |
| [`src/app/quotes/quotes.component.spec.ts`](quotes-dashboard/src/app/quotes/quotes.component.spec.ts) | 15 component tests (Vitest + `HttpTestingController`) |
| [`proxy.auto.mjs`](quotes-dashboard/proxy.auto.mjs) | Dev proxy for `npm start`: finds the running Quotes API |
| [`proxy.conf.json`](quotes-dashboard/proxy.conf.json), [`proxy.5158.json`](quotes-dashboard/proxy.5158.json), [`proxy.5159.json`](quotes-dashboard/proxy.5159.json) | Fixed proxies for the `start:*` scripts |
| [`package.json`](quotes-dashboard/package.json) | `start` / `start:*` scripts; no `zone.js` dependency |
| [`angular.json`](quotes-dashboard/angular.json) | `serve.options.proxyConfig`; component-style budget 8 kB / 12 kB |

### `src/main.ts`

```ts
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

bootstrapApplication(App, appConfig)
  .catch((err) => console.error(err));
```

### `src/app/app.config.ts`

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

### `src/app/app.ts`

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

### `src/app/models/quote.model.ts`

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

### `src/app/services/quote.service.ts`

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

### `src/app/quotes/quotes.component.ts`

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

### `proxy.auto.mjs`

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

### `proxy.conf.json`

```json
{
  "/api": {
    "target": "http://localhost:5235",
    "secure": false,
    "changeOrigin": true
  }
}
```

### `package.json` (scripts and dependencies; note: no `zone.js`)

```json
{
  "scripts": {
    "ng": "ng",
    "start": "ng serve --proxy-config proxy.auto.mjs",
    "start:week1": "ng serve --proxy-config proxy.conf.json",
    "start:day11-task1": "ng serve --proxy-config proxy.5158.json",
    "start:day11-task2": "ng serve --proxy-config proxy.5159.json",
    "start:day12": "ng serve --proxy-config proxy.5159.json",
    "build": "ng build",
    "watch": "ng build --watch --configuration development",
    "test": "ng test"
  },
  "dependencies": {
    "@angular/common": "^21.2.0",
    "@angular/compiler": "^21.2.0",
    "@angular/core": "^21.2.0",
    "@angular/forms": "^21.2.0",
    "@angular/platform-browser": "^21.2.0",
    "@angular/router": "^21.2.0",
    "rxjs": "~7.8.0",
    "tslib": "^2.3.0"
  }
}
```

---

## Part 3 — Verification log

### States and edges I exercised

**Live, against the real APIs** (local SQL Express, headless Chrome, and curl):

| Check | How | Result |
|---|---|---|
| Real Week-1 response | `curl :5235/api/quotes?page=1&size=10` | `{page:1,size:10,totalCount:7,totalPages:1,items:[{id,author,text}…]}` |
| Real day-12 response | `curl :5159/api/quotes?page=1&size=10` | Plain array of 10 `{id,author,text,createdAt,ownerId}` |
| Through the Angular proxy | `curl :4200/api/quotes?...` | Same JSON, 200 |
| Week-1 API rendered (zoneless) | Headless Chrome screenshot | *Paged API*, Total 7, Showing 7, Authors 5, 7 cards |
| Day-12 API rendered | Headless Chrome + manual run | *List API*, Quotes loaded 10, cards with dates ([screenshot](quotes-dashboard/src/app/Images/image1.png)) |
| Search updates the `computed()` live | Typed *Sample quote 9 by author 1* | *Showing* 1 of 10, only card #9 ([screenshot](quotes-dashboard/src/app/Images/image2.png)) |
| API stopped | Stopped the API, then clicked Refresh | "Couldn't load quotes", red *Offline* badge, Try again |
| Recovery | Restarted the API, then clicked Try again | Quotes come back |
| `size=0` edge | curl | 400 `{"errors":{"size":["Size must be between 1 and 100."]}}` |
| No CORS on the API | curl with `Origin: http://localhost:4200` | 200 but no `Access-Control-Allow-Origin` header |
| Auto-detect proxy | `npm start` with only 5159 up | Printed `[proxy] /api -> http://localhost:5159` and served day-12 quotes |
| Build | `npx ng build` | OK, no warnings, no zone.js chunk |
| Tests | `npx ng test --watch=false` | **16 / 16 pass** |

**In unit tests** ([quotes.component.spec.ts](quotes-dashboard/src/app/quotes/quotes.component.spec.ts)):

| Test | What it proves |
|---|---|
| Loading state + request params | Calls `GET /api/quotes` with `page=1&size=10`; shows "Loading quotes…" first |
| Reads the paged envelope | Uses `items` and `totalCount` (42 total with 3 items on the page) |
| `filteredQuotes` when **`searchTerm`** changes | Author match and text match, case-insensitive |
| `filteredQuotes` when **`quotes`** changes | With the term held fixed, new matching data appears: the `computed()` depends on both signals |
| `@empty` | "No quotes match …" when nothing matches |
| Empty API | "No quotes yet" when the API returns zero items |
| Unreachable API, then retry | Status 0 → error → Try again → cards |
| No stale total after a failed refresh | The counts disappear in the error state |
| Day-11/12 plain array | Loads, labels "Quotes loaded", shows dates |
| Unreadable body `{}` | Format error, never a fake empty list |
| Renamed field (`text` → `content`) | Format error naming the bad quote |
| Author chips | `authors()` counts correctly; a chip toggles the filter on and off |
| Proxy 500 vs real API 500 | `text/plain` 500 → "not responding"; `problem+json` 500 → "returned 500" |
| Refresh while loading | The in-flight request is cancelled |

### Bugs and wrong assumptions I caught and made the agent fix

1. **Wrong port in the brief.** The brief said `http://localhost:5000`, but `launchSettings.json` says **5235**.
   Port 5000 refuses connections (curl `000`). The agent used the real port.
2. **No CORS on the Week-1 API.** A browser on `localhost:4200` can't call `localhost:5235` directly.
   Fix: an Angular dev proxy plus a relative `/api/quotes` URL. The Week-1 API stays unchanged.
3. **Response shape.** `GET /api/quotes` returns a paged object, not a `Quote[]`. Typing it as an array would
   compile, because `http.get<T>` is only a cast, and then fail at runtime. The code reads `items`.
4. **Wrong error mapping.** The agent first assumed the dev proxy answers 502/504 when the API is down. Testing
   showed it answers **500 `text/plain`**, so the UI blamed the API ("returned 500") when it wasn't running.
   Fix: a 500 without a JSON body means "not responding"; a real ASP.NET 500 (`application/problem+json`) is
   still reported as an API error.
5. **Stale total shown next to an error** (found by running it manually). With the API stopped, the error box
   appeared but the page still said "Total quotes: 7" from the previous load.

   Fix: the counts render only inside `@if (status() === 'loaded')`, with a test.
6. **Another task's API silently showed "No quotes yet".** Pointing the app at the day-12 API made the page
   say *No quotes yet · Total quotes: 0*, although the API had sent 10 quotes. Day-12 returns a **plain array**,
   so `response.items` was `undefined`, and `?? []` turned that into a believable empty state.

   Fix: `toQuotesPage()` validates the body at runtime. It accepts both shapes (paged and list), checks every
   quote has `id` / `author` / `text`, and otherwise shows "The API answered, but in a format this dashboard
   can't read: …".
7. **Port mismatch.** The day-12 API was running on 5159, but `npm start` forwarded to 5235, so the page said
   Offline. Fix: `npm start` uses `proxy.auto.mjs`, which detects the running API and prints `[proxy] /api -> …`.
8. **Tooling.** `ng test` from a lowercase `d:\` path fails with "Vitest failed to find the runner", because the
   drive letter case makes Vitest load twice. Running it from `D:\` works.

The agent's first draft was already standalone, used `inject()`, and used `track quote.id`. I checked for the
common mistakes anyway, by searching for `NgModule`, `constructor(private`, `*ngIf`, `*ngFor` and `zone`: none were found.

### What would break if the API contract changed

| Change in the API | What happens in the UI |
|---|---|
| Rename `items` / `totalCount`, or return another shape | Clear error: "format this dashboard can't read: received an object with keys { … }" |
| Rename `id`, `author` or `text` in a quote | Clear error: "quote #n is missing id (number), author (string) or text (string)" |
| `id` no longer unique or stable | `track quote.id` breaks: DOM nodes are reused for the wrong quotes, and Angular warns about duplicate keys |
| `GET` starts requiring auth | 401/403 → "The API refused access … requires sign-in" |
| `size` limit lowered below 10 | 400 → "The API rejected the request (400 validation error)" |
| Port changes | Update one proxy file (or `QUOTES_API_PORT`); no app code changes |
| CORS added | Nothing breaks; the proxy is still used in development |

**Not verified:** a real 500 from a live API (unit test only); the day-11 APIs live (their source returns the same
plain array as day-12, but I only ran Week-1 and day-12); pages beyond page 1 (the UI loads page 1 only, so search
filters the loaded page, labelled "on this page").

---

## The real API contract

Only **GET** is used. The task only reads data, and `GET /api/quotes` is anonymous.

| Endpoint | Used? | Why |
|---|---|---|
| `GET /api/quotes?page=1&size=10` | ✅ Yes | Loads the quotes (and `totalCount` where the API sends it) |
| `GET /api/quotes/{id}` | ❌ No | No detail page |
| `POST /api/quotes` | ❌ No | Needs a JWT with `quotes.write` (login flow, token storage, interceptor): not part of Day 13 |
| `DELETE /api/quotes/{id}` | ❌ No | Needs auth plus ownership or the moderator role |

The two response shapes in this repo:

| API | Port | `GET /api/quotes` returns |
|---|---|---|
| Days 1–7 (Week-1, e.g. `day-5/piece-6`) | 5235 | `{ "page", "size", "totalCount", "totalPages", "items": [ { "id", "author", "text" } ] }` |
| `day-11/Task-1` | 5158 | `[ { "id", "author", "text", "createdAt", "ownerId" } ]` (no total) |
| `day-11/Task-2`, `day-12/piece-1`, `day-12/piece-2` | 5159 | same plain array |

Real Week-1 response:

```json
{ "page": 1, "size": 10, "totalCount": 7, "totalPages": 1,
  "items": [ { "id": 2, "author": "Seneca", "text": "Begin at once to live." } ] }
```

C# source: `Contracts/PagedQuotesResponse.cs` and `Contracts/QuoteResponse.cs` in `day-5/piece-6/QuotesApi`.
Validation: `page >= 1` and `1 <= size <= 100`, otherwise `400 application/problem+json`.

---

## Tech stack and versions

These are the versions this was built and verified with.

| Layer | Tool | Version used | Notes |
|---|---|---|---|
| Frontend framework | Angular (`@angular/core`, `common`, `platform-browser`…) | 21.2 | Standalone, zoneless by default |
| Angular tooling | Angular CLI + `@angular/build` (Vite + esbuild) | 21.2 | `ng new`, `ng serve`, `ng build`, `ng test` |
| Language | TypeScript | 5.9 | Strict mode (Angular default) |
| Reactive library | RxJS | 7.8 | Used by `HttpClient` (`Observable`, `map`) |
| Unit tests | Vitest + jsdom | 4.1 / 28 | Angular 21's default test runner (replaces Karma/Jasmine) |
| Runtime | Node.js + npm | 24.x LTS / 11.x | Angular 21 needs Node `^20.19`, `^22.12` or `^24` |
| Backend | ASP.NET Core minimal API (`day-5/piece-6/QuotesApi`) | .NET 10 | `global.json` pins SDK `10.0.100` (latest 10.0.x feature band) |
| Data access | Entity Framework Core (SQL Server provider) | 10.0 | Migrations run automatically at API startup |
| Database | SQL Server Express (`localhost\SQLEXPRESS`) | 2022 | Windows authentication (`Trusted_Connection=True`) |
| Browser | Chrome (or Edge) | current | DevTools for the console `effect()` logs |
| Editor (optional) | VS Code + *Angular Language Service* extension | current | Template type-checking and autocomplete |

The app adds **no extra npm packages** beyond what `ng new` installs: no UI library, no state library and no `zone.js`.

---

## What to download and install

Install these once. The `winget` commands work in PowerShell on Windows 10/11. Use the website instead if you prefer.

| # | Tool | Why it's needed | Install (PowerShell) | Download page |
|---|---|---|---|---|
| 1 | **Git** | Get the repository | `winget install Git.Git` | <https://git-scm.com/downloads> |
| 2 | **Node.js LTS** (includes npm) | Run Angular CLI, the dev server and the tests | `winget install OpenJS.NodeJS.LTS` | <https://nodejs.org> |
| 3 | **.NET 10 SDK** | Build and run the Quotes API | `winget install Microsoft.DotNet.SDK.10` | <https://dotnet.microsoft.com/download/dotnet/10.0> |
| 4 | **SQL Server 2022 Express** | Database for the Quotes API | `winget install Microsoft.SQLServer.2022.Express` | <https://www.microsoft.com/sql-server/sql-server-downloads> |
| 5 | **sqlcmd** (optional) | Insert sample quotes from the command line | `winget install Microsoft.Sqlcmd` | <https://learn.microsoft.com/sql/tools/sqlcmd/sqlcmd-utility> |
| 6 | **Chrome** or Edge | View the app and the DevTools console | `winget install Google.Chrome` | <https://www.google.com/chrome> |
| 7 | **VS Code** (optional) | Edit code | `winget install Microsoft.VisualStudioCode` | <https://code.visualstudio.com> |
| 8 | **Angular CLI** (optional, global) | Type `ng …` instead of `npx ng …` | `npm install -g @angular/cli@21` | <https://angular.dev/tools/cli> |

> SQL Server Express must be installed as the **named instance `SQLEXPRESS`** (the installer default), because the
> API's connection string is `Server=localhost\SQLEXPRESS;Database=QuotesApi;Trusted_Connection=True`.

**Check everything is installed.** Close and reopen PowerShell after installing, then run:

```powershell
git --version                       # git version 2.x
node -v                             # v24.x (or v22.12+ / v20.19+)
npm -v                              # 11.x
dotnet --list-sdks                  # must list a 10.0.x SDK
Get-Service 'MSSQL$SQLEXPRESS'      # Status: Running
```

---

## First-time setup

Do this once per machine. Afterwards, go straight to [How to run it](#how-to-run-it).

### 1. Get the code

```powershell
git clone <your-repo-url> D:\thinkSchool
cd D:\thinkSchool
```

### 2. Give the API its JWT signing key (user-secrets)

The Week-1 API validates its settings at startup and **refuses to start** without `Jwt:SigningKey`, a Base64 key
of at least 32 bytes. It is kept in .NET *user-secrets* on your machine, never in the repository. Skip this if
`dotnet user-secrets list` already shows `Jwt:SigningKey`.

```powershell
cd D:\thinkSchool\day-5\piece-6\QuotesApi
$bytes = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)   # works in PowerShell 5.1 and 7
$key = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Jwt:SigningKey" $key
dotnet user-secrets list            # should now list Jwt:SigningKey
```

Optional, to log in through Swagger in step 5: set a development user. The API creates it at startup.

```powershell
dotnet user-secrets set "SeedUser:Email" "dev@example.com"
dotnet user-secrets set "SeedUser:Password" "<choose a password>"
```

> If your user-secrets also contain `KeyVault:Uri`, the API reads Azure Key Vault at startup and needs you to be
> signed in (`az login`). Without that value it runs fully locally.

If startup prints another missing setting, its error message names the key to set.

### 3. Create the database

Nothing to do: at startup the API runs `db.Database.MigrateAsync()`, which creates the `QuotesApi` database and
its tables in SQL Express. You'll see EF Core migration logs the first time.

### 4. Install the Angular app's packages

```powershell
cd D:\thinkSchool\day-13\piece-1\quotes-dashboard
npm install                         # downloads Angular, Vite, Vitest… into node_modules (about 1–2 minutes)
```

### 5. Add some quotes (a new database is empty)

With an empty database the dashboard correctly shows *No quotes yet*. Add quotes in one of these ways
(the API must be running; see [How to run it](#how-to-run-it), step 1).

**Option A: SQL (quickest).** Requires `sqlcmd`.

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -E -d QuotesApi -Q "INSERT INTO Quotes (Author, Text, IsDeleted, OwnerId) VALUES (N'Seneca', N'Begin at once to live.', 0, NULL), (N'Grace Hopper', N'The most dangerous phrase is: we have always done it this way.', 0, NULL), (N'Ada Lovelace', N'That brain of mine is something more than merely mortal.', 0, NULL);"
```

**Option B: through the API with Swagger** (uses the seed user from step 2):

1. Open <http://localhost:5235/swagger>.
2. Call `POST /api/auth/login` with `{ "email": "...", "password": "..." }` and copy `access_token`.
3. Click **Authorize**, paste the token, then call `POST /api/quotes` with `{ "author": "Seneca", "text": "Begin at once to live." }`.

Then click **Refresh** in the dashboard.

---

## How to run it

Every time, you need **two terminals**: one for the API, one for the Angular app. **Start the API first.**

### Step 1: Start the API (terminal 1)

```powershell
Get-Service 'MSSQL$SQLEXPRESS'                     # must be Running (Start-Service it as admin if not)
cd D:\thinkSchool\day-5\piece-6\QuotesApi          # Week-1 API (this task)
dotnet run --launch-profile http
```

Wait for `Now listening on: http://localhost:5235`. Check it by opening
<http://localhost:5235/api/quotes?page=1&size=10>: you should see JSON with `items`.

For another task's API, `cd` into its folder instead (e.g. `D:\thinkSchool\day-12\piece-1\QuotesApi`) and run the
same command. It listens on that task's port (see [the API contract](#the-real-api-contract)).

### Step 2: Start the Angular app (terminal 2)

```powershell
cd D:\thinkSchool\day-13\piece-1\quotes-dashboard
npm start
```

`npm start` runs `ng serve --proxy-config proxy.auto.mjs`. It checks ports 5235, then 5159, then 5158, forwards
`/api` to the first one with a running API, and prints which one it picked:

```
[proxy] /api -> http://localhost:5235  (Week-1 Quotes API (days 1-7))
...
  ➜  Local:   http://localhost:4200/
```

> The port is chosen once, when `npm start` starts. If you start or switch the API later, stop `npm start`
> (Ctrl+C) and run it again.

To pick an API yourself:

| API | Command |
|---|---|
| Days 1–7 (5235) | `npm run start:week1` |
| day-11/Task-1 (5158) | `npm run start:day11-task1` |
| day-11/Task-2 (5159) | `npm run start:day11-task2` |
| day-12 (5159) | `npm run start:day12` |
| Any port | `$env:QUOTES_API_PORT='5159'; npm start` |

### Step 3: Open <http://localhost:4200> and try it

| Try this | You should see | Concept |
|---|---|---|
| Just load the page | Badge *Paged API · days 1–7*, tiles Total / Showing / Authors, the cards | `@switch (status())`, signals rendering |
| Type `seneca` or `dream` | The list filters; *Showing* updates | `computed()` re-runs when `searchTerm` changes |
| Click an author chip, then click it again | That author only, then everything | `searchTerm.update()` → `computed()` |
| Type `zzz` | "No quotes match…" + Clear search | `@for … @empty` |
| Click **Refresh** | Skeleton cards, then the quotes | `@if (isLoading())`, `@case ('loading')` |
| Stop the API (Ctrl+C in terminal 1), then click **Refresh** | "Couldn't load quotes", red *Offline* badge, no stale totals | Error state |
| Start the API again, then click **Try again** | The quotes come back | Recovery |
| F12 → Console while searching | `[QuotesDashboard] search "…" -> n of m quotes on this page` | `effect()` |
| Narrow the browser window | Cards reflow into one column | Responsive CSS grid |

### Step 4: Tests and production build

```powershell
cd D:\thinkSchool\day-13\piece-1\quotes-dashboard
npx ng test --watch=false     # Test Files 2 passed, Tests 16 passed
npx ng build                  # production build in dist/quotes-dashboard (no warnings)
```

> Use an uppercase `D:\` path for tests. With lowercase `d:\`, Vitest fails with "failed to find the runner".

### Step 5: Stop everything

Press **Ctrl+C** in both terminals.

### Command reference

| Command (in `quotes-dashboard/`) | What it does |
|---|---|
| `npm install` | Install packages (first time, or after `package.json` changes) |
| `npm start` | Dev server on :4200; auto-detects the running API |
| `npm run start:week1` / `start:day11-task1` / `start:day11-task2` / `start:day12` | Dev server with a fixed API port |
| `npm start -- --port 4300` | Dev server on another port |
| `npx ng test --watch=false` | Run the 16 unit tests once |
| `npx ng test` | Run tests in watch mode |
| `npx ng build` | Production build into `dist/quotes-dashboard` |

### Troubleshooting

| Problem | Fix |
|---|---|
| "The Quotes API is not responding" / *Offline* | Check the `[proxy] /api -> …` line in terminal 2. Usually `npm start` was started before the API: start the API, then restart `npm start`. |
| "format this dashboard can't read" | That API's `GET /api/quotes` returns another shape (e.g. `day-5/piece-1` returns `{}`). Use another task's API. |
| "The API refused access (401/403)" | That task's `GET /api/quotes` requires sign-in. |
| *No quotes yet* | The database is empty: add quotes ([First-time setup, step 5](#5-add-some-quotes-a-new-database-is-empty)). |
| API exits with `Jwt:SigningKey is missing` | Do [First-time setup, step 2](#2-give-the-api-its-jwt-signing-key-user-secrets). |
| API fails with a SQL / database error | Start SQL Express: `Start-Service 'MSSQL$SQLEXPRESS'` (admin), and check that the instance name is `SQLEXPRESS`. |
| `dotnet run` says the SDK in `global.json` isn't found | Install the .NET 10 SDK (`dotnet --list-sdks` must show 10.0.x). |
| `npm` / `node` not recognised | Reopen PowerShell after installing Node.js. |
| Port 4200 in use | `npm start -- --port 4300` |
| Direct call to `http://localhost:<port>` blocked by CORS | Expected; the app must call `/api/...` through the proxy. |
| "Vitest failed to find the runner" | Run from `D:\`, not `d:\`. |

---

## All concepts used

Every concept this task uses, and where it appears. The most important ones are explained in more depth in
[Concepts explained](#concepts-explained).

### Angular

| Concept | What it is | Where it's used here |
|---|---|---|
| **Standalone components** | Components that declare their own `imports`; no `NgModule` | `App`, `QuotesComponent` |
| **`bootstrapApplication()`** | Starts an app from a root standalone component | `main.ts` |
| **`ApplicationConfig` / providers** | App-wide services registered with functions | `app.config.ts` |
| **`provideHttpClient(withFetch())`** | Registers `HttpClient`, using the browser `fetch` API | `app.config.ts` |
| **`provideBrowserGlobalErrorListeners()`** | Reports uncaught errors to Angular's `ErrorHandler` | `app.config.ts` |
| **Zoneless change detection** | No zone.js; views update when signals or events notify Angular | whole app |
| **`signal()`** | Writable reactive value: `quotes`, `searchTerm`, `status`… | `quotes.component.ts` |
| **`.set()` / `.update()`** | Replace a signal's value / derive it from the previous one | `loadQuotes()`, `toggleAuthor()` |
| **`computed()`** | Read-only, memoized derived value | `filteredQuotes`, `authors`, `isLoading`, `sourceLabel` |
| **`effect()`** | Runs a side effect when the signals it reads change | console logging of searches |
| **`inject()`** | Function-based dependency injection | `HttpClient`, `QuoteService`, `DestroyRef` |
| **`@Injectable({ providedIn: 'root' })`** | App-wide singleton service, tree-shakable | `QuoteService` |
| **`DestroyRef.onDestroy()`** | Cleanup when the component is destroyed | unsubscribes the in-flight request |
| **`@if` / `@else`** | Conditional rendering | counts, chips, empty list, button label |
| **`@switch` / `@case` / `@default`** | Choose one branch by value | loading / error / loaded; the header badge |
| **`@for (…; track …)`** | List rendering with identity tracking | cards (`track quote.id`), chips (`track author.name`), skeletons (`track n`) |
| **`@empty`** | Fallback when a `@for` list is empty | "No quotes match …" |
| **Interpolation `{{ }}`** | Render a value as text | quote text, author, counts |
| **Property binding `[x]`** | Set a DOM property | `[value]`, `[disabled]` |
| **Event binding `(x)`** | Listen to a DOM event | `(input)`, `(click)` |
| **Class / attribute / style bindings** | `[class.x]`, `[attr.aria-pressed]`, `[style.--hue]` | active chip, ARIA state, per-author colour (CSS custom property) |
| **Pipes** | Format values in templates | `DatePipe` (`date: 'mediumDate'`) for `createdAt` |
| **Component styles** | CSS scoped to one component (emulated encapsulation) | `quotes.component.css` |
| **Build budgets** | Size limits checked by `ng build` | `angular.json` (`anyComponentStyle` 8 kB / 12 kB) |
| **Dev-server proxy** | `ng serve` forwards `/api` to the backend | `proxy.auto.mjs`, `proxy.*.json` |

### TypeScript

| Concept | Where |
|---|---|
| **Interfaces** for API data (`Quote`, `PagedQuotesResponse`, `QuotesPage`) | `quote.model.ts` |
| **Union types** (`'loading' \| 'error' \| 'loaded'`, `'paged' \| 'list'`) | `LoadStatus`, `QuotesSource` |
| **`unknown` + runtime narrowing** (`Array.isArray`, `typeof`) to validate JSON safely | `toQuotesPage()`, `toQuote()` |
| **Custom error class** (`UnexpectedResponseShapeError extends Error`) + `instanceof` | service + `describeError()` |
| **`readonly` fields, `private`, optional properties (`createdAt?`)** | component, model |
| **Generics** (`signal<Quote[]>`, `computed<AuthorChip[]>`) | component |

### RxJS and HTTP

| Concept | Where |
|---|---|
| **`Observable`** returned by `HttpClient.get()` | `QuoteService.getQuotes()` |
| **`pipe(map(...))`** to transform the response | shape validation in the service |
| **`subscribe({ next, error })`** | `loadQuotes()` |
| **`Subscription.unsubscribe()`** to cancel a request in flight | Refresh / destroy |
| **`HttpParams`** for query strings (`page`, `size`) | service |
| **`HttpErrorResponse`** (status, headers) | `describeError()` |
| **HTTP status codes**: 0 (network), 400, 401/403, 404, 500, 502/504 | error mapping |

### Web platform and API concepts

| Concept | Where |
|---|---|
| **REST `GET` with pagination** (`page`, `size`, `totalCount`, `totalPages`) | Week-1 API contract |
| **API contract and contract drift** (paged object vs plain array) | `toQuotesPage()` |
| **CORS** and why the browser blocks cross-origin reads | dev proxy |
| **Same-origin proxying** (`/api` → `localhost:<port>`) | `proxy.auto.mjs` |
| **ProblemDetails** (`application/problem+json`) vs plain-text errors | telling a proxy 500 from an API 500 |
| **`fetch` with timeout** (`AbortSignal.timeout`) for probing ports | `proxy.auto.mjs` |
| **Environment variables** (`QUOTES_API_PORT`) | proxy override |
| **ES modules with top-level `await`** | `proxy.auto.mjs` |

### Testing

| Concept | Where |
|---|---|
| **Vitest** (Angular 21's default runner) with **jsdom** | `ng test` |
| **`TestBed`** for configuring and creating standalone components | specs |
| **`provideHttpClientTesting()` + `HttpTestingController`** for faking the API (`expectOne`, `flush`, `error`, `verify`) | `quotes.component.spec.ts` |
| **`fixture.whenStable()`** to wait for zoneless rendering | every test |
| **Testing states and edges**: loading, loaded, empty, no match, error, retry, stale data, contract drift, cancellation | 16 tests |

### UI, CSS and accessibility

| Concept | Where |
|---|---|
| **Responsive CSS grid** (`repeat(auto-fill, minmax(290px, 1fr))`) | card grid, stat tiles |
| **CSS custom properties** (`--hue`, `--brand`), with a stable colour per author from a hash | cards, avatars |
| **Skeleton loading** with a shimmer animation | loading state |
| **`prefers-reduced-motion`** turns animations off for users who ask | `quotes.component.css` |
| **ARIA**: `role="status"`, `role="alert"`, `aria-live`, `aria-pressed`, `aria-label`, a visually hidden label | template |
| **Focus-visible outlines** for keyboard users | buttons, chips, search |

### Backend (the Week-1 API this app reads)

| Concept | Where |
|---|---|
| **ASP.NET Core minimal API** (`MapGroup`, `MapGet`, `.AllowAnonymous()`) | `day-5/piece-6/QuotesApi/Extensions/QuoteEndpointExtensions.cs` |
| **C# records as response contracts**, serialized as camelCase JSON | `Contracts/PagedQuotesResponse.cs`, `QuoteResponse.cs` |
| **Validation → 400 ProblemDetails** (`Results.ValidationProblem`) | `page` / `size` checks |
| **EF Core + SQL Server**, with migrations applied at startup | `Program.cs` (`MigrateAsync`) |
| **launchSettings.json** profiles (port 5235) | `Properties/launchSettings.json` |
| **User-secrets** for local secrets (`Jwt:SigningKey`) | first-time setup |

### Working with an AI agent

| Concept | What it means here |
|---|---|
| **Briefing** | Name the real endpoint, the real fields, and constraints such as "no NgModule" and "inject()" ([Part 1](#part-1--my-brief-to-the-agent)) |
| **Reviewing the diff like a junior's first PR** | Search for `NgModule`, constructor DI, `*ngIf`/`*ngFor` and `zone`; read every file ([Part 2](#part-2--the-agents-output-verbatim)) |
| **Verifying against the real system** | curl the real API, render in a real browser, stop the API on purpose ([Part 3](#part-3--verification-log)) |
| **Catching wrong assumptions** | Port 5000, the response shape, the proxy's 500, the stale total, contract drift |
| **Defending the result** | Explain *why* each choice was made, and what breaks if the contract changes |

---

## Concepts explained

### Signals: `signal()`, `computed()`, `effect()`

A **signal** is a value that tells Angular when it changes. You read it by calling it (`quotes()`), and change it
with `.set(value)` or `.update(fn)`. When a template or a `computed()` reads a signal, Angular records that
dependency automatically.

```ts
readonly quotes = signal<Quote[]>([]);   // writable source state
readonly searchTerm = signal('');

readonly filteredQuotes = computed(() => {        // derived from TWO signals
  const term = this.searchTerm().trim().toLowerCase();
  return this.quotes().filter(q => q.author.toLowerCase().includes(term) || q.text.toLowerCase().includes(term));
});
```

- **`computed()`** is *derived, read-only and memoized*. It re-calculates only when one of the signals it read
  changes, and only when someone reads it. `filteredQuotes` depends on both `quotes` and `searchTerm`, so
  typing in the search box **or** a Refresh with new data both update it. It can't be `set()`, so derived
  state can't drift out of sync.
- **`effect()`** runs code *because* signals changed, such as logging, saving to `localStorage`, or calling a
  non-Angular library. Here it logs each search. It must not be used to calculate state (`effect(() =>
  this.filtered.set(...))` is an anti-pattern): use `computed()` for that.
- **Why signals instead of plain fields?** Angular knows exactly which views read which signals, so it can update
  only what changed. That precision is what makes zoneless change detection possible.

### Zoneless change detection: what changes

**Before (zone.js):** zone.js patched every browser async API (`setTimeout`, `Promise`, XHR, `fetch`, DOM
events). After *any* of them finished, Angular ran change detection over the whole component tree, "just in
case" something changed. That is simple, but it's wasteful and somewhat magical: change detection ran even
when nothing on screen changed.

**Now (Angular 21, zoneless by default):** there is no zone.js, so Angular doesn't know when async work finishes.
It re-renders only when it is **notified**:

| Notification | Example in this app |
|---|---|
| A signal read by a template changes | `this.quotes.set(page.items)` after the HTTP call |
| A template event listener fires | `(input)="onSearch($event)"`, `(click)="loadQuotes()"` |
| `ChangeDetectorRef.markForCheck()` | not needed here |
| `AsyncPipe` emits | not used here |

**What this means in practice:**

- If you change a *plain class field* inside `subscribe()` or `setTimeout()`, the screen **won't update**. That is
  why every piece of view state in this component is a signal.
- Bundles are smaller (no zone.js; this app's initial bundle is about 52 kB transferred), there's less change
  detection work, and stack traces are cleaner (no zone frames).
- To confirm it's zoneless: `package.json` has no `zone.js`, `angular.json` has no `polyfills`, and
  `app.config.ts` has no `provideZoneChangeDetection()`.

### Standalone components

Each component declares what it uses in its own `imports` array (here `QuotesComponent` imports only `DatePipe`),
and the app starts with `bootstrapApplication(App, appConfig)`. There is no `AppModule` or `@NgModule`.
Providers (like `provideHttpClient()`) go in `app.config.ts`.

### `inject()` instead of constructor injection

```ts
private readonly http = inject(HttpClient);          // instead of constructor(private http: HttpClient)
private readonly quoteService = inject(QuoteService);
```

It works in field initializers. Dependencies sit next to where they are used, it composes well with
functions (guards, interceptors, helpers), and it avoids long constructor parameter lists.

### Built-in control flow: `@if`, `@for`, `@switch`

```html
@switch (status()) {
  @case ('loading') { …skeletons… }
  @case ('error')   { …error + Try again… }
  @case ('loaded')  {
    @for (quote of filteredQuotes(); track quote.id) { …card… }
    @empty { No quotes match "…" }
  }
}
```

- This syntax is built into the compiler, so it needs no `CommonModule` / `NgIf` / `NgFor` imports. It also
  type-checks better and is faster than `*ngIf` / `*ngFor`.
- **`track` is required in `@for`.** It tells Angular how to recognise the same item between renders, so it can
  reuse DOM nodes instead of destroying and recreating them. `track quote.id` works because the API's `id` is
  unique and stable. Tracking by `$index`, or by an unstable key, would reuse the wrong card when the list is
  filtered.
- `@empty` renders when the list is empty: here, when the search matches nothing.

### Why a dev proxy?

The Quotes APIs have no CORS policy, so the browser blocks a page on `localhost:4200` from reading responses
from `localhost:5235`. The Angular dev server forwards `/api/*` to the API instead. To the browser this is
same-origin, so no CORS is needed, and the Week-1 API stays unchanged.

### Why validate the response at runtime?

`http.get<T>()` is only a TypeScript type assertion. Nothing checks the JSON at runtime. A changed contract
would otherwise show up as blank cards or a fake "No quotes yet". `toQuotesPage()` turns a contract change into a
clear error message (bug 6 in the verification log).

---

## Project structure

```
day-13/piece-1/
├── README.md                     ← this file (task submission)
└── quotes-dashboard/             ← Angular 21 app (ng new, standalone, zoneless, Vitest)
    ├── proxy.auto.mjs            ← npm start: finds the running Quotes API
    ├── proxy.conf.json           ← fixed → :5235 (Week-1)
    ├── proxy.5158.json           ← fixed → :5158 (day-11/Task-1)
    ├── proxy.5159.json           ← fixed → :5159 (day-11/Task-2, day-12)
    ├── package.json / angular.json
    └── src/
        ├── main.ts               ← bootstrapApplication (no AppModule)
        ├── styles.css            ← global font and background
        └── app/
            ├── app.config.ts     ← provideHttpClient(withFetch()); zoneless
            ├── app.ts            ← root standalone component
            ├── Images/           ← screenshots used in this README
            ├── models/quote.model.ts
            ├── services/quote.service.ts
            └── quotes/
                ├── quotes.component.ts / .html / .css
                └── quotes.component.spec.ts
```

---

## Commit and PR (manual)

```bash
git checkout main && git pull
git checkout -b day-13-piece-1-signals-zoneless
git add day-13/
git commit -m "Add Day 13 Angular 21 zoneless signals Quotes Dashboard"
git push -u origin day-13-piece-1-signals-zoneless
gh pr create --base main --title "Day 13: Signals + zoneless + standalone" --body "Angular 21 standalone, zoneless Quotes Dashboard against the Week-1 API (also works with the day-11/12 APIs). See day-13/piece-1/README.md for the brief, the agent output and the verification log."
```

`node_modules/`, `dist/` and `.angular/` are ignored by `quotes-dashboard/.gitignore`.
