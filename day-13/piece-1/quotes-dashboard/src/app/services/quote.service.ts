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
