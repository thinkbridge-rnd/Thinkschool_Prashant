/**
 * Week-1 Quotes API contract (day-5/piece-6/QuotesApi/Contracts):
 *
 *   GET /api/quotes?page={page}&size={size}  -> PagedQuotesResponse   (page >= 1, size 1..100, else 400)
 *   GET /api/quotes/{id}                     -> QuoteResponse         (404, empty body, if missing or soft-deleted;
 *                                                                      400 problem+json if id <= 0)
 *   POST /api/quotes  CreateQuoteRequest     -> 201 QuoteResponse     (400 ValidationProblem { errors: { author|text|owner: [..] } };
 *                                                                      401 no token; 403 token without quotes.write
 *                                                                      or without a user identity)
 *
 *   record QuoteResponse(int Id, string Author, string Text);
 *   record PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items);
 *
 * ASP.NET Core serialises these as camelCase JSON.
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
 * Limits from Domain/Quote.cs (Quote.Create). The API TRIMS both values first, then checks:
 *   author: required, at most 200 characters
 *   text:   required, at most 1000 characters
 * There is no minimum length beyond "not blank after trimming".
 */
export const AUTHOR_MAX_LENGTH = 200;
export const TEXT_MAX_LENGTH = 1000;

/** QuoteResponse. Day-11/12 APIs also send createdAt; Week-1 does not, so it is optional. */
export interface Quote {
  id: number;
  author: string;
  text: string;
  createdAt?: string;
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
