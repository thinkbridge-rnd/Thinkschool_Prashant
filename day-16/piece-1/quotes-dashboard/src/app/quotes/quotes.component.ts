import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { Observable, Subscription, catchError, map, of, startWith, switchMap, timer } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import { CreateQuoteComponent } from '../create-quote/create-quote.component';
import { Quote, QuotesPage, RemoteData } from '../models/quote.model';
import { AddedQuotesService } from '../services/added-quotes.service';
import { QuoteService } from '../services/quote.service';
import { avatarHue, describeError, initials, parseQuoteId, quoteTransitionName } from './quote-view';

export const PAGE_SIZE = 20;
/** Wait for a pause in typing before asking the API for an id. */
const SEARCH_DELAY_MS = 300;

interface IdSearch {
  id: number;
  state: RemoteData<Quote[]>;
}

@Component({
  selector: 'app-quotes',
  imports: [RouterLink, CreateQuoteComponent],
  templateUrl: './quotes.component.html',
  styleUrl: './quotes.component.css',
})
export class QuotesComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly added = inject(AddedQuotesService);
  readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  private listRequest?: Subscription;
  private countRequest?: Subscription;

  // ---- source state (writable signals) ----
  /** Loading / error / data of GET /api/quotes?page&size. */
  readonly list = signal<RemoteData<QuotesPage>>({ status: 'idle' });
  readonly page = signal(1);
  /** Total from countQuotes(), for APIs whose list has no total. */
  private readonly counted = signal<number | null>(null);
  readonly searchTerm = signal('');
  /** The quote just added with the form, to offer a link to its page. */
  readonly created = signal<Quote | null>(null);

  readonly skeletons = Array.from({ length: PAGE_SIZE }, (_, index) => index);

  // ---- derived state (computed) ----
  readonly listPage = computed(() => {
    const state = this.list();
    return state.status === 'loaded' ? state.data : null;
  });
  private readonly addedIds = computed(() => new Set(this.added.quotes().map((quote) => quote.id)));
  /** The page from the API. Page 1 also has this user's added quotes on top; without them they'd be on the last page. */
  readonly quotes = computed(() => {
    const items = this.listPage()?.items ?? [];
    if (this.page() !== 1) return items;
    const ids = this.addedIds();

      // remove on thing!   ...items.filter((quote) => !ids.has(quote.id))

    return [...this.added.quotes(),...items.filter((quote) => !ids.has(quote.id))]; 
  });
  readonly listLoading = computed(() => this.list().status === 'loading');

  /** "42" or "#42" searches by id, across all quotes. Anything else filters the page shown. */
  readonly searchedId = computed(() => parseQuoteId(this.searchTerm().trim().replace(/^#/, '')));

  private readonly idSearch = toSignal(
    toObservable(this.searchedId).pipe(
      // switchMap drops the previous id, so typing "42" never ends up showing quote 4.
      switchMap((id) => (id === null ? of(null) : this.findById(id))),
    ),
    { initialValue: null },
  );

  /** What the list shows: the id search while there is one, otherwise the page, filtered by author or text. */
  readonly results = computed((): RemoteData<Quote[]> => {
    const id = this.searchedId();
    if (id !== null) {
      const search = this.idSearch();
      return search?.id === id ? search.state : { status: 'loading' };
    }
    const list = this.list();
    if (list.status !== 'loaded') return list;
    const term = this.searchTerm().trim().toLowerCase();
    const matches = (quote: Quote) =>
      quote.author.toLowerCase().includes(term) || quote.text.toLowerCase().includes(term);
    return { status: 'loaded', data: term ? this.quotes().filter(matches) : this.quotes() };
  });
  readonly shownQuotes = computed(() => {
    const state = this.results();
    return state.status === 'loaded' ? state.data : [];
  });
  readonly failure = computed(() => {
    const state = this.results();
    return state.status === 'error' ? state : null;
  });

  /** Null while it is not known. */
  readonly total = computed(() => {
    const data = this.listPage();
    if (!data) return null;
    if (data.totalCount !== null) return data.totalCount;
    if (isLastPage(data)) return (data.page - 1) * data.size + data.items.length;
    return this.counted();
  });
  readonly totalPages = computed(() => {
    const total = this.total();
    return total === null ? null : Math.max(1, Math.ceil(total / PAGE_SIZE));
  });
  readonly pageLabel = computed(() => {
    const pages = this.totalPages();
    return pages === null ? `Page ${this.page()}` : `Page ${this.page()} of ${pages}`;
  });
  readonly canGoBack = computed(() => this.page() > 1 && !this.listLoading());
  readonly canGoForward = computed(() => {
    const data = this.listPage();
    if (!data || this.listLoading()) return false;
    const pages = this.totalPages();
    // Without a total, assume more while a full page comes back.
    return pages === null ? data.items.length === data.size : this.page() < pages;
  });

  /** "Offline" only if the API never answered: a 400 or a 500 comes from an API that is running. */
  private readonly listErrorLabel = computed(() => {
    const state = this.list();
    if (state.status !== 'error') return 'Connecting…';
    return state.unavailable ? 'Offline' : 'Request failed';
  });

  readonly sourceLabel = computed(() => {
    switch (this.listPage()?.source) {
      case 'paged':
        return 'Paged API · days 1–7';
      case 'list':
        return 'List API · days 11–12';
      default:
        return this.listErrorLabel();
    }
  });

  constructor() {
    inject(Title).setTitle('Quotes Dashboard');
    this.destroyRef.onDestroy(() => {
      this.listRequest?.unsubscribe();
      this.countRequest?.unsubscribe();
    });

    // Back from /quotes/:id: show the page the user left straight away (the View Transition needs its card
    // in the DOM), then refresh it in the background.
    const previous = this.quoteService.lastPage;
    if (previous) this.list.set({ status: 'loaded', data: previous });
    this.added.refresh();
    this.loadPage(previous?.page ?? 1, previous !== null);
  }

  // ---- list: GET /api/quotes?page&size=20 ----

  refresh(): void {
    this.added.refresh();
    this.loadPage(this.page());
  }

  /** Previous / Next. The buttons are below the list, so go back up to its start. */
  goTo(page: number, list: HTMLElement): void {
    this.loadPage(page);
    list.scrollIntoView?.();
  }

  loadPage(page: number, keepCurrent = false): void {
    // Cancel the previous request, so a slow page 1 can't overwrite page 2.
    this.listRequest?.unsubscribe();
    this.page.set(page);
    if (!keepCurrent) this.list.set({ status: 'loading' });

    this.listRequest = this.quoteService.getQuotes(page, PAGE_SIZE).subscribe({
      next: (data) => {
        this.list.set({ status: 'loaded', data });
        if (data.totalCount === null && !isLastPage(data)) this.loadTotal();
      },
      error: (error: unknown) => this.list.set({ status: 'error', ...describeError(error, 'the quotes list') }),
    });
  }

  private loadTotal(): void {
    this.countRequest?.unsubscribe();
    this.countRequest = this.quoteService.countQuotes().subscribe({
      next: (total) => this.counted.set(total),
      error: () => this.counted.set(null), // paging still works, only without "of N"
    });
  }

  // ---- search by id: GET /api/quotes/{id} ----

  private findById(id: number): Observable<IdSearch> {
    return timer(SEARCH_DELAY_MS).pipe(
      switchMap(() => this.quoteService.getQuote(id)),
      map((quote): RemoteData<Quote[]> => ({ status: 'loaded', data: [quote] })),
      catchError((error: unknown) =>
        of<RemoteData<Quote[]>>({ status: 'error', ...describeError(error, `quote #${id}`) }),
      ),
      startWith<RemoteData<Quote[]>>({ status: 'loading' }),
      map((state) => ({ id, state })),
    );
  }

  // ---- create: POST /api/quotes (CreateQuoteComponent) ----

  /** The response body is the full quote, so page 1 shows it on top at once; the list and total reload behind it. */
  onQuoteCreated(quote: Quote): void {
    this.created.set(quote);
    this.added.add(quote);
    this.loadPage(1, this.page() === 1 && this.listPage() !== null);
  }

  // ---- search ----

  onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }

  clearSearch(): void {
    this.searchTerm.set('');
  }

  // ---- view helpers ----

  isAdded(id: number): boolean {
    return this.addedIds().has(id);
  }

  readonly initials = initials;
  readonly avatarHue = avatarHue;
  readonly transitionName = quoteTransitionName;
}

/** A page that is not full is the last one. An empty page past the end says nothing about the total. */
function isLastPage(data: QuotesPage): boolean {
  return data.items.length < data.size && (data.items.length > 0 || data.page === 1);
}
