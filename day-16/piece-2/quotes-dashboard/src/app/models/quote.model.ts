/**
 * Week-1 Quotes API, http://localhost:5235 (day-5/piece-6/QuotesApi, Contracts/ and QuoteEndpointExtensions.cs):
 *
 *   GET    /api/quotes?page={page}&size={size}  -> PagedQuotesResponse  (page >= 1, size 1..100, else 400)
 *   GET    /api/quotes/{id}                     -> QuoteResponse        (404, empty body, if missing or soft-deleted;
 *                                                                        400 problem+json if id <= 0)
 *   POST   /api/quotes  CreateQuoteRequest      -> 201 QuoteResponse    (400 ValidationProblem; 401 no token;
 *                                                                        403 token without quotes.write or a user)
 *   DELETE /api/quotes/{id}                     -> 204                  (401 no token; 403 not the owner; 404 missing)
 *
 *   record QuoteResponse(int Id, string Author, string Text);
 *   record PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items);
 *
 * The day-11 APIs (:5158, :5159) also work: their list is a plain QuoteResponse[] without a total, and their
 * QuoteResponse also has createdAt and ownerId. ASP.NET Core serialises everything as camelCase JSON.
 */

/**
 * POST /api/quotes body: record CreateQuoteRequest(string? Author, string? Text).
 * Only these two fields. The owner comes from the caller's token, never from the body.
 */
export interface CreateQuoteRequest {
  author: string;
  text: string;
}

/**
 * Limits from Domain/Quote.cs in the Week-1 API (:5235). The day-11 APIs are stricter (author 2-100,
 * text 5-500); there the form shows the API's own 400 message next to the field.
 */
export const AUTHOR_MAX_LENGTH = 200;
export const TEXT_MAX_LENGTH = 1000;

/** QuoteResponse. `id` is also the /quotes/:id route parameter. The :5235 API sends no createdAt or ownerId. */
export interface Quote {
  id: number;
  author: string;
  text: string;
  /** ISO 8601, always with a time zone (see toQuote). */
  createdAt?: string;
  /** Null for a quote without an owner. */
  ownerId?: string | null;
}

/** PagedQuotesResponse, exactly as GET /api/quotes returns it. */
export interface PagedQuotesResponse {
  page: number;
  size: number;
  totalCount: number;
  totalPages: number;
  items: Quote[];
}

/** Which response shape the running API used for the list. */
export type QuotesSource = 'paged' | 'list';

/** What the service hands to the component for one page of the list. */
export interface QuotesPage {
  items: Quote[];
  page: number;
  size: number;
  /** Total across all pages for 'paged'; null for 'list' APIs (day-11/12), which send no total. */
  totalCount: number | null;
  /** Known for 'paged'; null for 'list' (the UI then enables Next while a full page comes back). */
  totalPages: number | null;
  source: QuotesSource;
}

/**
 * Loading / error / data for one request, as ONE signal value.
 * A discriminated union, so the template can't show data next to an error,
 * or an old error next to new data.
 */
export type RemoteData<T> =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'error'; message: string; notFound: boolean; unavailable: boolean }
  | { status: 'loaded'; data: T };
