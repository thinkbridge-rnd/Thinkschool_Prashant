import { Injectable, inject, signal } from '@angular/core';
import { catchError, forkJoin, of } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import { AppError } from '../http/app-error';
import { Quote } from '../models/quote.model';
import { QuoteService } from './quote.service';

const MAX_ADDED = 20;

/**
 * The quotes this user added in this browser, newest first.
 * GET /api/quotes sorts by id, oldest first, so a new quote never reaches the first page: the list shows these
 * above it. Only ids are stored (per user, in localStorage); the quotes always come from GET /api/quotes/{id}.
 */
@Injectable({ providedIn: 'root' })
export class AddedQuotesService {
  private readonly auth = inject(AuthService);
  private readonly quoteService = inject(QuoteService);

  private readonly added = signal<Quote[]>([]);
  readonly quotes = this.added.asReadonly();
  /** Whose quotes `added` holds, so another user signing in never sees them. */
  private loadedKey = '';

  add(quote: Quote): void {
    this.store([quote.id, ...this.ids().filter((id) => id !== quote.id)].slice(0, MAX_ADDED));
    this.show([quote]);
  }

  remove(id: number): void {
    this.store(this.ids().filter((other) => other !== id));
    this.show([]);
  }

  /** Reads the quotes again from the API, and forgets the deleted ones. */
  refresh(): void {
    const key = this.key();
    if (key !== this.loadedKey) {
      this.added.set([]);
      this.loadedKey = key;
    }
    const requests = this.ids().map((id) =>
      this.quoteService.getQuote(id).pipe(
        catchError((error: unknown) => {
          if (error instanceof AppError && error.kind === 'notFound' && this.key() === key) {
            this.remove(id);
          }
          return of(null);
        }),
      ),
    );
    if (requests.length === 0) return;
    forkJoin(requests).subscribe((quotes) => {
      if (this.key() === key) this.show(quotes.filter((quote) => quote !== null));
    });
  }

  /** Newer copies replace older ones; a quote added while refresh() was waiting is kept. */
  private show(latest: Quote[]): void {
    const known = new Map([...this.added(), ...latest].map((quote) => [quote.id, quote]));
    this.added.set(this.ids().flatMap((id) => known.get(id) ?? []));
  }

  private key(): string {
    return `quotes-dashboard.added.${this.auth.email() ?? ''}`;
  }

  private ids(): number[] {
    try {
      const value: unknown = JSON.parse(localStorage.getItem(this.key()) ?? '[]');
      return Array.isArray(value) ? value.filter((id) => Number.isSafeInteger(id)) : [];
    } catch {
      return []; // not JSON
    }
  }

  private store(ids: number[]): void {
    localStorage.setItem(this.key(), JSON.stringify(ids));
  }
}
