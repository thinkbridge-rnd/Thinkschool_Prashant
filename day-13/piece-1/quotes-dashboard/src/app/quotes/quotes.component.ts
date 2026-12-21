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
