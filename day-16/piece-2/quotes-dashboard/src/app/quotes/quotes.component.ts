import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { Observable, catchError, map, of, startWith, switchMap, timer } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import { CreateQuoteComponent } from '../create-quote/create-quote.component';
import { Quote, RemoteData } from '../models/quote.model';
import { QuoteService } from '../services/quote.service';
import { avatarHue, describeError, initials, parseQuoteId, quoteTransitionName } from './quote-view';
import { PAGE_SIZE, QuotesStore } from './quotes.store';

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
  /** The list: quotes, loading, error, page, total. This component only keeps what belongs to its own screen. */
  readonly store = inject(QuotesStore);
  private readonly quoteService = inject(QuoteService);
  readonly auth = inject(AuthService);

  readonly searchTerm = signal('');
  /** The quote just added with the form, to offer a link to its page. */
  readonly created = signal<Quote | null>(null);
  /** The quote the "are you sure" pop-up is about. */
  readonly toDelete = signal<Quote | null>(null);

  readonly skeletons = Array.from({ length: PAGE_SIZE }, (_, index) => index);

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
      // The search result is not part of the store's list, so a delete has to be applied to it here.
      if (this.store.isDeleted(id)) {
        return { status: 'error', message: `Quote #${id} was deleted.`, notFound: true, unavailable: false };
      }
      const search = this.idSearch();
      return search?.id === id ? search.state : { status: 'loading' };
    }
    const list = this.store.list();
    if (list.status !== 'loaded') return list;
    const quotes = this.store.quotes();
    const term = this.searchTerm().trim().toLowerCase();
    const matches = (quote: Quote) =>
      quote.author.toLowerCase().includes(term) || quote.text.toLowerCase().includes(term);
    return { status: 'loaded', data: term ? quotes.filter(matches) : quotes };
  });
  readonly shownQuotes = computed(() => {
    const state = this.results();
    return state.status === 'loaded' ? state.data : [];
  });
  readonly failure = computed(() => {
    const state = this.results();
    return state.status === 'error' ? state : null;
  });

  readonly pageLabel = computed(() => {
    const pages = this.store.totalPages();
    return pages === null ? `Page ${this.store.page()}` : `Page ${this.store.page()} of ${pages}`;
  });

  /** "Offline" only if the API never answered: a 400 or a 500 comes from an API that is running. */
  private readonly listErrorLabel = computed(() => {
    const error = this.store.error();
    if (!error) return 'Connecting…';
    return error.unavailable ? 'Offline' : 'Request failed';
  });

  readonly sourceLabel = computed(() => {
    switch (this.store.data()?.source) {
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
    this.store.open();
  }

  /** Previous / Next. The buttons are below the list, so go back up to its start. */
  goTo(page: number, list: HTMLElement): void {
    this.store.loadPage(page);
    list.scrollIntoView?.();
  }

  // ---- delete: ask first, in the pop-up ----

  askDelete(quote: Quote, dialog: HTMLDialogElement): void {
    this.toDelete.set(quote);
    dialog.showModal();
  }

  confirmDelete(dialog: HTMLDialogElement): void {
    dialog.close();
    const quote = this.toDelete();
    if (quote) this.store.delete(quote.id);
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

  // ---- search ----

  onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }

  clearSearch(): void {
    this.searchTerm.set('');
  }

  // ---- view helpers ----

  readonly initials = initials;
  readonly avatarHue = avatarHue;
  readonly transitionName = quoteTransitionName;
}
