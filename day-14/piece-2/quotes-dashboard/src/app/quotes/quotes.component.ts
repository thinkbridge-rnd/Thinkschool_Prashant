import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Title } from '@angular/platform-browser';
import { Subscription } from 'rxjs';

import { CreateQuoteComponent } from '../create-quote/create-quote.component';
import { Quote, QuotesPage, RemoteData } from '../models/quote.model';
import { QuoteService, UnexpectedResponseShapeError } from '../services/quote.service';

export const PAGE_SIZE = 5;
const APP_TITLE = 'Quotes Dashboard';

@Component({
  selector: 'app-quotes',
  imports: [DatePipe, CreateQuoteComponent],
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
  /** True while the detail shows the 201 body of POST /api/quotes, not a GET /api/quotes/{id}. */
  readonly detailFromCreate = signal(false);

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
    this.detailFromCreate.set(false);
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
    this.detailFromCreate.set(false);
    this.detail.set({ status: 'idle' });
  }

  /** "Open quote #" box. The API route is /{id:int}: a non-number would hit a different route (401), so check first. */
  openById(value: string): void {
    const id = Number(value.trim());
    if (!Number.isInteger(id) || id < 1) {
      this.detailRequest?.unsubscribe();
      this.selectedId.set(null);
      this.detailFromCreate.set(false);
      this.detail.set({ status: 'error', message: 'Enter a quote id: a whole number of 1 or more.', notFound: false });
      return;
    }
    this.select(id);
  }

  // ---- create: POST /api/quotes (CreateQuoteComponent) ----

  /**
   * The 201 body is the full QuoteResponse, so the detail pane shows it without another GET.
   * The list is ordered by id, so a new quote lands on the LAST page: with the paged API
   * we know which page that is (totalCount + 1). The list API (day-11/12) has no total:
   * reload the current page. Either way, exactly one list request.
   */
  onQuoteCreated(quote: Quote): void {
    this.detailRequest?.unsubscribe();
    this.selectedId.set(quote.id);
    this.detailFromCreate.set(true);
    this.detail.set({ status: 'loaded', data: quote });

    const data = this.listPage();
    if (data?.source === 'paged' && data.totalCount !== null) {
      this.loadPage(Math.max(1, Math.ceil((data.totalCount + 1) / PAGE_SIZE)));
    } else {
      this.refresh();
    }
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
