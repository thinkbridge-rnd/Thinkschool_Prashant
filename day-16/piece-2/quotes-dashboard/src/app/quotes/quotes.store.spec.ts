import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import emptyPage from '../../testing/contract/quotes-empty-page.json';
import { answers, provideApiTesting } from '../../testing/http-testing';
import { AuthService } from '../auth/auth.service';
import { PagedQuotesResponse, Quote } from '../models/quote.model';
import { PAGE_SIZE, QuotesStore } from './quotes.store';

const noContent = { status: 204, statusText: 'No Content' };

/** Quotes with these ids, in the Week-1 envelope { page, size, totalCount, totalPages, items }. */
function paged(ids: number[], page = 1, totalCount = ids.length): PagedQuotesResponse {
  const items: Quote[] = ids.map((id) => ({ id, author: `Author ${id}`, text: `Text ${id}` }));
  return { page, size: PAGE_SIZE, totalCount, totalPages: Math.ceil(totalCount / PAGE_SIZE), items };
}

describe('QuotesStore', () => {
  let store: QuotesStore;
  let http: HttpTestingController;

  const ids = () => store.quotes().map((quote) => quote.id);
  const listRequest = (): TestRequest => http.expectOne((r) => r.method === 'GET' && r.url === '/api/quotes');
  const deleteRequest = (id: number) => http.expectOne({ method: 'DELETE', url: `/api/quotes/${id}` });

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([]), ...provideApiTesting()] });
    store = TestBed.inject(QuotesStore);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  // ---------- loading / success / empty / error ----------

  it('requests nothing until it is opened', () => {
    expect(store.list().status).toBe('idle');
    expect(store.isEmpty()).toBe(false);
  });

  it('loading, then the quotes, page and totalCount', () => {
    store.open();
    expect(store.loading()).toBe(true);
    expect(store.isEmpty()).toBe(false); // not known yet

    listRequest().flush(paged([1, 2], 1, 42));
    expect(store.loading()).toBe(false);
    expect(store.error()).toBeNull();
    expect(ids()).toEqual([1, 2]);
    expect(store.hasQuotes()).toBe(true);
    expect([store.page(), store.totalCount(), store.totalPages()]).toEqual([1, 42, 3]);
  });

  it('empty: only after the API answered with no items', () => {
    store.open();
    listRequest().flush({ ...emptyPage, page: 1, totalCount: 0, totalPages: 0 });
    expect(store.isEmpty()).toBe(true);
    expect(store.hasQuotes()).toBe(false);
    expect(store.totalCount()).toBe(0);
  });

  it('error: no old quotes next to it, not "empty", and refresh() recovers', () => {
    store.open();
    listRequest().flush(paged([1]));
    store.refresh();
    listRequest().flush('proxy error', answers.proxyDown);
    expect(store.error()?.unavailable).toBe(true);
    expect(ids()).toEqual([]);
    expect(store.isEmpty()).toBe(false);

    store.refresh();
    listRequest().flush(paged([1]));
    expect(store.error()).toBeNull();
    expect(ids()).toEqual([1]);
  });

  // ---------- concurrent requests ----------

  it('the latest load wins: a slow page 1 is cancelled', () => {
    store.open();
    const slow = listRequest();
    store.loadPage(2);
    expect(slow.cancelled).toBe(true);
    listRequest().flush(paged([21], 2, 21));
    expect([store.page(), ...ids()]).toEqual([2, 21]);
  });

  it('a list that was read before the DELETE cannot bring the quote back', () => {
    store.open();
    listRequest().flush(paged([1, 2, 3]));
    store.delete(2);
    deleteRequest(2).flush(null, noContent);
    expect(ids()).toEqual([1, 3]);
    listRequest().flush(paged([1, 2, 3])); // stale: still has #2
    expect(ids()).toEqual([1, 3]);
  });

  it('two deletes at once are tracked separately, and a second click sends nothing', () => {
    store.open();
    listRequest().flush(paged([1, 2, 3]));
    store.delete(1);
    store.delete(2);
    store.delete(1);
    const first = deleteRequest(1);
    const second = deleteRequest(2);

    second.flush(null, noContent);
    expect([store.isDeleting(1), store.isDeleting(2)]).toEqual([true, false]);
    const reload = listRequest();
    first.flush(null, { status: 403, statusText: 'Forbidden' });
    reload.flush(paged([1, 3]));
    expect(ids()).toEqual([1, 3]);
    expect(store.isDeleting(1)).toBe(false);
    expect(store.deleteError()).toContain('Quote #1 was not deleted'); // the other success did not hide it
  });

  it('changing page while a DELETE runs: the user stays on the new page', () => {
    store.open();
    listRequest().flush(paged([1, 2], 1, 40));
    store.delete(1);
    store.loadPage(2);
    listRequest().flush(paged([21, 22], 2, 40));
    deleteRequest(1).flush(null, noContent);
    expect(listRequest().request.params.get('page')).toBe('2');
    expect(ids()).toEqual([21, 22]);
  });

  // ---------- delete ----------

  it('deleting the only quote on the last page goes back one page', () => {
    store.open();
    listRequest().flush(paged([1], 1, 21));
    store.loadPage(2);
    listRequest().flush(paged([21], 2, 21));
    store.delete(21);
    deleteRequest(21).flush(null, noContent);
    const reload = listRequest();
    expect(reload.request.params.get('page')).toBe('1');
    reload.flush(paged([1], 1, 20));
    expect([store.page(), store.totalPages()]).toEqual([1, 1]);
  });

  it('404 on DELETE means it is already gone: removed, no error', () => {
    store.open();
    listRequest().flush(paged([1, 2]));
    store.delete(1);
    deleteRequest(1).flush(null, answers.notFoundEmpty);
    listRequest().flush(paged([2]));
    expect(ids()).toEqual([2]);
    expect(store.deleteError()).toBeNull();
  });

  it('API down on DELETE: the quote stays, and the message does not claim to know', () => {
    store.open();
    listRequest().flush(paged([1]));
    store.delete(1);
    deleteRequest(1).flush('proxy error', answers.proxyDown);
    expect(ids()).toEqual([1]);
    expect(store.deleteError()).toContain('may not have been deleted');
  });

  // ---------- create ----------

  it('create: on top at once, and page 1 reloads for the new total', () => {
    store.open();
    listRequest().flush(paged([1], 1, 1));
    store.create({ author: 'Author 9', text: 'Text 9' }).subscribe();
    http.expectOne({ method: 'POST', url: '/api/quotes' }).flush({ id: 9, author: 'Author 9', text: 'Text 9' }, { status: 201, statusText: 'Created' });
    expect(ids()).toEqual([9, 1]);
    expect(store.isAdded(9)).toBe(true);
    listRequest().flush(paged([1, 9]));
    expect(ids()).toEqual([9, 1]); // once, not twice
    expect(store.totalCount()).toBe(2);

    store.delete(9);
    deleteRequest(9).flush(null, noContent);
    expect(ids()).toEqual([1]);
    listRequest().flush(paged([1]));
  });

  it('create: a 400 goes to the caller and leaves the list alone', () => {
    store.open();
    listRequest().flush(paged([1]));
    let failed = false;
    store.create({ author: '', text: '' }).subscribe({ error: () => (failed = true) });
    http.expectOne({ method: 'POST', url: '/api/quotes' }).flush({ errors: { author: ['Author is required.'] } }, answers.badRequest);
    expect(failed).toBe(true);
    expect(store.error()).toBeNull();
    expect(ids()).toEqual([1]);
  });

  // ---------- lifetime ----------

  it('opening again keeps the page and shows it at once; another user starts clean', () => {
    store.open();
    listRequest().flush(paged([1], 1, 21));
    store.loadPage(2);
    listRequest().flush(paged([21], 2, 21));

    store.open();
    expect([store.page(), ...ids()]).toEqual([2, 21]); // before any answer
    listRequest().flush(paged([21], 2, 21));

    TestBed.inject(AuthService).login('other@example.com', 'x').subscribe();
    http.expectOne('/api/auth/login').flush({ access_token: 'a', refresh_token: 'r', expires_in: 900 });
    store.open();
    expect([store.page(), store.loading(), ...ids()]).toEqual([1, true]);
    listRequest().flush(paged([1], 1, 21));
  });

  // ---------- contract ----------

  it('contract: "results" instead of "items", or "quoteId" instead of "id", is an error, not an empty list', () => {
    store.open();
    const { items, ...rest } = paged([1]);
    listRequest().flush({ ...rest, results: items });
    expect(store.error()?.message).toContain('expected a paged object { items[], totalCount }');
    expect(store.isEmpty()).toBe(false);

    store.refresh();
    listRequest().flush({ ...rest, items: [{ quoteId: 1, author: 'A', text: 'T' }] });
    expect(store.error()?.message).toContain('missing id (number)');
  });
});
