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
