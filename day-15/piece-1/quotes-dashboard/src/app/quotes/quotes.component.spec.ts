import { HttpHeaders } from '@angular/common/http';
import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';

import invalidPaging from '../../testing/contract/quotes-invalid-paging.400.json';
import { answers, provideApiTesting } from '../../testing/http-testing';
import { PagedQuotesResponse, Quote } from '../models/quote.model';
import { PAGE_SIZE, QuotesComponent } from './quotes.component';

// Real Week-1 data shape (GET /api/quotes and GET /api/quotes/{id} on :5235).
const QUOTES: Quote[] = [
  { id: 2, author: 'Seneca', text: 'Begin at once to live.' },
  { id: 5, author: 'Grace Hopper', text: 'The most dangerous phrase is: we have always done it this way.' },
  { id: 6, author: 'Ada Lovelace', text: 'The more I study, the more insatiable I feel.' },
];

function paged(items: Quote[], page = 1, totalCount = 7): PagedQuotesResponse {
  return { page, size: PAGE_SIZE, totalCount, totalPages: Math.ceil(totalCount / PAGE_SIZE), items };
}

describe('QuotesComponent (list + detail)', () => {
  let fixture: ComponentFixture<QuotesComponent>;
  let component: QuotesComponent;
  let http: HttpTestingController;

  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) => el().querySelector(selector)?.textContent ?? '';
  const rows = () => el().querySelectorAll('.quote-row');
  const listRequest = (): TestRequest => http.expectOne((r) => r.url === '/api/quotes');
  const detailRequest = (id: number): TestRequest => http.expectOne(`/api/quotes/${id}`);
  const render = () => fixture.whenStable();

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [QuotesComponent],
      providers: provideApiTesting(),
    });
    fixture = TestBed.createComponent(QuotesComponent);
    component = fixture.componentInstance;
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  // ---------------- list ----------------

  it('list: shows loading, then calls GET /api/quotes?page=1&size=5', async () => {
    await render();
    const req = listRequest();
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('size')).toBe(String(PAGE_SIZE));
    expect(text('.list-panel [role="status"]')).toContain('Loading quotes');
    req.flush(paged(QUOTES));
  });

  it('list: renders items[] and totalCount from the paged envelope', async () => {
    listRequest().flush(paged(QUOTES, 1, 7));
    await render();
    expect(rows().length).toBe(3);
    expect(text('.counts')).toContain('7 total');
    expect(text('.pager__label')).toContain('Page 1 of 2');
  });

  it('list: empty items[] shows the empty state, not a blank panel', async () => {
    listRequest().flush(paged([], 1, 0));
    await render();
    expect(text('.list-panel')).toContain('No quotes yet');
  });

  it('list: API down (proxy 500 text/plain) shows an error, and Try again recovers', async () => {
    listRequest().flush('Error occurred while trying to proxy', {
      status: 500,
      statusText: 'Internal Server Error',
      headers: new HttpHeaders({ 'Content-Type': 'text/plain' }),
    });
    await render();
    expect(text('.list-panel [role="alert"]')).toContain('not responding');
    expect(text('.source-badge')).toContain('Offline');
    expect(el().querySelector('.counts')).toBeNull(); // no stale total next to the error

    component.refresh();
    listRequest().flush(paged(QUOTES));
    await render();
    expect(rows().length).toBe(3);
  });

  it('list: a 400 shows the API’s message, and the badge does not claim the API is offline', async () => {
    listRequest().flush(invalidPaging, answers.badRequest);
    await render();
    expect(text('.list-panel [role="alert"]')).toContain('Size must be between 1 and 100.');
    expect(text('.source-badge')).not.toContain('Offline');
    expect(text('.source-badge')).toContain('Request failed');
  });

  it('list: Next asks for page 2 and the pager respects totalPages', async () => {
    listRequest().flush(paged(QUOTES, 1, 7));
    await render();
    component.nextPage();
    const req = listRequest();
    expect(req.request.params.get('page')).toBe('2');
    req.flush(paged([QUOTES[0], QUOTES[1]], 2, 7));
    await render();
    expect(component.canGoForward()).toBe(false);
    expect(component.canGoBack()).toBe(true);
  });

  it('list race: a slow page-1 response cannot overwrite page 2', async () => {
    listRequest().flush(paged(QUOTES, 1, 7));
    component.loadPage(1); // refresh page 1 (slow)...
    const slowPage1 = listRequest();
    component.loadPage(2); // ...user moves to page 2 before it answers
    expect(slowPage1.cancelled).toBe(true);
    listRequest().flush(paged([{ id: 8, author: 'Prashant', text: 'Page two quote.' }], 2, 7));
    await render();
    expect(component.page()).toBe(2);
    expect(text('.quote-list')).toContain('Page two quote.');
  });

  it('list: filteredQuotes reacts to searchTerm (author or text)', async () => {
    listRequest().flush(paged(QUOTES));
    component.searchTerm.set('hopper');
    await render();
    expect(component.filteredQuotes().map((q) => q.id)).toEqual([5]);
    component.searchTerm.set('zzz');
    await render();
    expect(text('.quote-list')).toContain('No quotes on this page match');
  });

  // ---------------- detail ----------------

  it('detail: clicking a row calls GET /api/quotes/{id} and renders the quote', async () => {
    listRequest().flush(paged(QUOTES));
    await render();
    (rows()[1] as HTMLButtonElement).click();
    await render();
    expect(text('.detail-panel [role="status"]')).toContain('Loading quote #5');
    detailRequest(5).flush(QUOTES[1]);
    await render();
    expect(text('.detail__text')).toContain('always done it this way');
    expect(rows()[1].getAttribute('aria-pressed')).toBe('true');
    expect(TestBed.inject(Title).getTitle()).toContain('#5 · Grace Hopper');
  });

  it('detail race: click A then B, A answers last; B stays on screen', async () => {
    listRequest().flush(paged(QUOTES));
    component.select(2);
    const slowA = detailRequest(2);
    component.select(6);
    expect(slowA.cancelled).toBe(true);
    detailRequest(6).flush(QUOTES[2]);
    await render();
    expect(component.selectedId()).toBe(6);
    expect(text('.detail__text')).toContain('insatiable');
  });

  it('list/detail interleave: refreshing the list does not touch an open or loading detail', async () => {
    listRequest().flush(paged(QUOTES));
    component.select(5);
    const detail = detailRequest(5);
    component.refresh(); // list reloads while the detail is in flight
    listRequest().flush(paged(QUOTES));
    detail.flush(QUOTES[1]); // detail answers after the list
    await render();
    expect(component.detail().status).toBe('loaded');
    expect(text('.detail__text')).toContain('always done it this way');
    expect(rows().length).toBe(3);
  });

  it('detail 404 (real API: empty body for a missing/soft-deleted quote) says "not found", not "no endpoint"', async () => {
    listRequest().flush(paged(QUOTES));
    component.openById('1');
    detailRequest(1).flush(null, { status: 404, statusText: 'Not Found' });
    await render();
    expect(text('.detail-panel [role="alert"]')).toContain('Quote not found');
    expect(text('.detail-panel')).toContain('Quote #1 was not found');
    expect(text('.detail-panel')).not.toContain('endpoint');
  });

  it('detail: a server error offers Try again, which re-requests the same id', async () => {
    listRequest().flush(paged(QUOTES));
    component.select(2);
    detailRequest(2).flush(
      { title: 'boom', status: 500 },
      { status: 500, statusText: 'Internal Server Error', headers: new HttpHeaders({ 'Content-Type': 'application/json' }) },
    );
    await render();
    expect(text('.detail-panel [role="alert"]')).toContain('returned 500');
    component.retryDetail();
    detailRequest(2).flush(QUOTES[0]);
    await render();
    expect(text('.detail__text')).toContain('Begin at once to live.');
  });

  it('open by id: non-numbers are rejected without a request (the API would route /api/quotes/abc to a 401)', async () => {
    listRequest().flush(paged(QUOTES));
    component.openById('abc');
    component.openById('0');
    await render();
    http.expectNone((r) => r.url.startsWith('/api/quotes/'));
    expect(text('.detail-panel [role="alert"]')).toContain('whole number of 1 or more');
  });

  it('open by id: shows the 400 validation message from the API', async () => {
    listRequest().flush(paged(QUOTES));
    component.select(-3); // bypasses the box check, as a stale link would
    detailRequest(-3).flush(
      { title: 'One or more validation errors occurred.', status: 400, errors: { id: ['ID must be greater than zero.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await render();
    expect(text('.detail-panel')).toContain('ID must be greater than zero.');
  });

  // ---------------- create (Day 14) ----------------

  it('create: a 201 shows the new quote in the detail WITHOUT a GET, and loads the last page once', async () => {
    listRequest().flush(paged(QUOTES, 1, 7)); // 7 quotes -> the 8th is on page 2 of 5
    await render();
    const created: Quote = { id: 9, author: 'Marcus Aurelius', text: 'You have power over your mind.' };

    component.onQuoteCreated(created);

    http.expectNone('/api/quotes/9'); // the 201 body is the QuoteResponse: no detail request
    const req = listRequest();
    expect(req.request.params.get('page')).toBe('2');
    req.flush(paged([QUOTES[0], QUOTES[1], created], 2, 8));
    await render();
    expect(text('.detail__text')).toContain('You have power over your mind.');
    expect(text('.quote-list')).toContain('Marcus Aurelius');
    // Honest source label: this detail came from the POST's 201 body, not a GET.
    expect(text('.detail__source')).toContain('POST /api/quotes');
    expect(text('.detail__source')).not.toContain('GET');

    // Selecting a row afterwards is a real GET again.
    component.select(2);
    detailRequest(2).flush(QUOTES[0]);
    await render();
    expect(text('.detail__source')).toContain('GET /api/quotes/2');
  });

  it('create: the form is rendered inside the dashboard', async () => {
    listRequest().flush(paged(QUOTES));
    await render();
    expect(el().querySelector('app-create-quote form')).not.toBeNull();
  });

  // ---------------- contract checks ----------------

  it('contract: a renamed field in the detail ("content" instead of "text") is an error, not a blank card', async () => {
    listRequest().flush(paged(QUOTES));
    component.select(2);
    detailRequest(2).flush({ id: 2, author: 'Seneca', content: 'Begin at once to live.' });
    await render();
    expect(text('.detail-panel [role="alert"]')).toContain('quote 2 is missing id (number), author (string) or text (string)');
  });

  it('contract: a list that is neither the paged envelope nor an array is an error', async () => {
    listRequest().flush({ data: QUOTES });
    await render();
    expect(text('.list-panel [role="alert"]')).toContain('an object with keys { data }');
  });

  it('contract: the day-11/12 plain array still works (no total, Next while a full page comes back)', async () => {
    listRequest().flush([...QUOTES, QUOTES[0], QUOTES[1]].map((q, i) => ({ ...q, id: i + 1, createdAt: '2026-01-05T10:00:00Z' })));
    await render();
    expect(rows().length).toBe(5);
    expect(text('.counts')).toContain('5 on this page');
    expect(component.canGoForward()).toBe(true);
  });
});
