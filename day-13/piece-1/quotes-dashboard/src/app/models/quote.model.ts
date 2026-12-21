/**
 * One quote as the dashboard uses it.
 * Every Quotes API in this repo sends at least { id, author, text } (camelCase).
 * Day-11/12 also send createdAt (and ownerId, which the UI ignores).
 */
export interface Quote {
  id: number;
  author: string;
  text: string;
  createdAt?: string;
}

/**
 * Week-1 wire shape (days 1-7), QuotesApi.Contracts.PagedQuotesResponse:
 *   record PagedQuotesResponse(int Page, int Size, int TotalCount, int TotalPages, IReadOnlyList<QuoteResponse> Items);
 */
export interface PagedQuotesResponse {
  page: number;
  size: number;
  totalCount: number;
  totalPages: number;
  items: Quote[];
}

/** Which response shape the running API used. */
export type QuotesSource = 'paged' | 'list';

/** What the service hands to the component, whatever API is running. */
export interface QuotesPage {
  items: Quote[];
  /** Total across all pages for 'paged'; only this page's count for 'list'. */
  totalCount: number;
  /** false for 'list' APIs (day-11/12): they send no total, so totalCount = items.length. */
  totalIsExact: boolean;
  source: QuotesSource;
}
