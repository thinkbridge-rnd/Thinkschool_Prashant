import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';

import { CreateQuoteRequest, Quote, QuotesPage } from '../models/quote.model';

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

  /**
   * POST /api/quotes. Sends exactly { author, text }; answers 201 with the QuoteResponse.
   * Needs a bearer token with the quotes.write scope (see proxy.auto.mjs, QUOTES_API_TOKEN).
   */
  createQuote(request: CreateQuoteRequest): Observable<Quote> {
    const body: CreateQuoteRequest = { author: request.author, text: request.text };
    return this.http
      .post<unknown>(QUOTES_API_URL, body)
      .pipe(map((response) => toQuote(response, 'the created quote')));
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
