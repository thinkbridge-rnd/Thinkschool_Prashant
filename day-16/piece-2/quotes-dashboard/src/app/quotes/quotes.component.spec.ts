import { HttpHeaders } from '@angular/common/http';
import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import invalidPaging from '../../testing/contract/quotes-invalid-paging.400.json';
import { answers, provideApiTesting } from '../../testing/http-testing';
import { PagedQuotesResponse, Quote } from '../models/quote.model';
import { QuotesComponent } from './quotes.component';
import { PAGE_SIZE, QuotesStore } from './quotes.store';

// Real Week-1 data shape (GET /api/quotes and GET /api/quotes/{id} on :5235).
const QUOTES: Quote[] = [
  { id: 2, author: 'Seneca', text: 'Begin at once to live.' },
  { id: 5, author: 'Grace Hopper', text: 'The most dangerous phrase is: we have always done it this way.' },
  { id: 6, author: 'Ada Lovelace', text: 'The more I study, the more insatiable I feel.' },
];

function paged(items: Quote[], page = 1, totalCount = 17): PagedQuotesResponse {
  return { page, size: PAGE_SIZE, totalCount, totalPages: Math.ceil(totalCount / PAGE_SIZE), items };
}

describe('QuotesComponent (form + list)', () => {
  let fixture: ComponentFixture<QuotesComponent>;
  let component: QuotesComponent;
  let store: QuotesStore;
  let http: HttpTestingController;

  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) => el().querySelector(selector)?.textContent ?? '';
  const rows = () => el().querySelectorAll('.quote-row');
  const hrefs = () => [...el().querySelectorAll('.quote-row__view')].map((a) => a.getAttribute('href'));
  const pager = (label: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('.pager button')].find((b) => b.textContent?.includes(label))!;
  const fullPage = (from: number) => Array.from({ length: PAGE_SIZE }, (_, i) => ({ ...QUOTES[0], id: from + i }));
  const countRequest = () => http.expectOne('/api/quotes/authors');
  const listRequest = (): TestRequest => http.expectOne((r) => r.method === 'GET' && r.url === '/api/quotes');
  const create = (quote: Quote) => {
    store.create({ author: quote.author, text: quote.text }).subscribe();
    http.expectOne({ method: 'POST', url: '/api/quotes' }).flush(quote, { status: 201, statusText: 'Created' });
  };
  const search = async (term: string) => {
    component.searchTerm.set(term);
    await render();
    await new Promise((resolve) => setTimeout(resolve, 350)); // the typing pause
  };
  const render = () => fixture.whenStable();

  beforeEach(() => {
    localStorage.clear();
    setUp();
  });

  function setUp(): void {
    TestBed.configureTestingModule({
      imports: [QuotesComponent],
      providers: [provideRouter([]), ...provideApiTesting()],
    });
    fixture = TestBed.createComponent(QuotesComponent);
    component = fixture.componentInstance;
    store = TestBed.inject(QuotesStore);
    http = TestBed.inject(HttpTestingController);
  }

  afterEach(() => http.verify());

  // ---------------- list ----------------

  it('list: shows loading, then calls GET /api/quotes?page=1&size=20', async () => {
    await render();
    const req = listRequest();
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('size')).toBe('20');
    expect(text('.list-panel [role="status"]')).toContain('Loading quotes');
    req.flush(paged(QUOTES));
  });

  it('list: shows items[] and the total from the paged envelope', async () => {
    listRequest().flush(paged(QUOTES, 1, 17));
    await render();
    expect(rows().length).toBe(3);
    expect(text('.counts')).toContain('17 quotes');
    expect(text('.pager__label')).toBe('Page 1 of 1');
    expect(pager('Next').disabled).toBe(true);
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

    store.refresh();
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

  it('Next and Previous reach every page; the total comes from the author counts', async () => {
    listRequest().flush(fullPage(1));
    countRequest().flush([{ quoteCount: 15 }, { quoteCount: 6 }]);
    await render();
    expect(text('.counts')).toContain('21 quotes');
    expect(text('.pager__label')).toBe('Page 1 of 2');
    expect(pager('Previous').disabled).toBe(true);

    pager('Next').click();
    const second = listRequest();
    expect(second.request.params.get('page')).toBe('2');
    second.flush([{ ...QUOTES[0], id: 21 }]);
    await render();
    expect(hrefs()).toEqual(['/quotes/21']);
    expect(text('.pager__label')).toBe('Page 2 of 2');
    expect(pager('Next').disabled).toBe(true);

    pager('Previous').click();
    expect(listRequest().request.params.get('page')).toBe('1');
  });

  it('a full last page does not offer an empty next page', async () => {
    listRequest().flush(fullPage(1));
    countRequest().flush([{ quoteCount: PAGE_SIZE }]);
    await render();
    expect(pager('Next').disabled).toBe(true);
  });

  it('paging still works when the total cannot be read', async () => {
    listRequest().flush(fullPage(1));
    countRequest().flush(null, answers.notFoundEmpty);
    await render();
    expect(text('.pager__label')).toBe('Page 1');
    expect(pager('Next').disabled).toBe(false);
  });

  it('list race: a slow page 1 cannot overwrite page 2', async () => {
    const slow = listRequest();
    store.loadPage(2);
    expect(slow.cancelled).toBe(true);
    listRequest().flush([{ ...QUOTES[0], id: 21 }]);
    await render();
    expect(hrefs()).toEqual(['/quotes/21']);
  });

  it('list race: refreshing cancels a slow earlier request', async () => {
    const slow = listRequest();
    store.refresh();
    expect(slow.cancelled).toBe(true);
    listRequest().flush(paged(QUOTES));
    await render();
    expect(rows().length).toBe(3);
  });

  it('the form comes before the list, and there is no detail pane', async () => {
    listRequest().flush(paged(QUOTES));
    await render();
    const form = el().querySelector('app-create-quote') as HTMLElement;
    const list = el().querySelector('.list-panel') as HTMLElement;
    expect(form.compareDocumentPosition(list) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(el().querySelector('.detail-panel')).toBeNull();
    expect(hrefs()[1]).toBe('/quotes/5');
    expect(text('.quote-row__view')).toContain('View details');
  });

  // ---------------- search ----------------

  it('search by name filters the quotes shown, without a request', async () => {
    listRequest().flush(paged(QUOTES));
    await search('hopper');
    expect(component.shownQuotes().map((q) => q.id)).toEqual([5]);
    await search('zzz');
    expect(text('.quote-list')).toContain('No quotes on this page match');
  });

  it.each(['44003', ' #44003 '])('search by id "%s" finds a quote that is not in the list', async (term) => {
    listRequest().flush(paged(QUOTES));
    await search(term);
    http.expectOne('/api/quotes/44003').flush({ id: 44003, author: 'RAM', text: 'A new quote.' });
    await render();
    expect(rows().length).toBe(1);
    expect(hrefs()).toEqual(['/quotes/44003']);
    expect(el().querySelector('.pager')).toBeNull(); // a page number does not describe a search result

    component.clearSearch();
    await render();
    expect(rows().length).toBe(3);
  });

  it('search by id: typing on asks only for the final id', async () => {
    listRequest().flush(paged(QUOTES));
    component.searchTerm.set('4');
    await render();
    await search('44');
    http.expectNone('/api/quotes/4');
    http.expectOne('/api/quotes/44').flush({ id: 44, author: 'A', text: 'T' });
  });

  it('search by id: a 404 says there is no such quote', async () => {
    listRequest().flush(paged(QUOTES));
    await search('999999');
    http.expectOne('/api/quotes/999999').flush(null, answers.notFoundEmpty);
    await render();
    expect(text('.list-panel [role="alert"]')).toContain('No quote #999999');
  });

  // ---------------- create (Day 14) ----------------

  it('create: from any page, goes to page 1 with the new quote on top and no quote left out', async () => {
    listRequest().flush(fullPage(1));
    countRequest().flush([{ quoteCount: 21 }]);
    store.loadPage(2);
    listRequest().flush([{ ...QUOTES[0], id: 21 }]);

    create({ id: 22, author: 'RAM', text: 'Where are you now?' });
    http.expectNone('/api/quotes/22');
    listRequest().flush(fullPage(1));
    countRequest().flush([{ quoteCount: 22 }]);
    await render();
    expect(hrefs()).toEqual(['/quotes/22', ...fullPage(1).map((quote) => `/quotes/${quote.id}`)]);
    expect(el().querySelectorAll('.quote-row__added').length).toBe(1);
    expect(text('.counts')).toContain('22 quotes');

    // It also has its own place, on the last page.
    store.loadPage(2);
    listRequest().flush([{ ...QUOTES[0], id: 21 }, { id: 22, author: 'RAM', text: 'Where are you now?' }]);
    await render();
    expect(hrefs()).toEqual(['/quotes/21', '/quotes/22']);
  });

  it('create: after a reload, added quotes are read again by id, and deleted ones are forgotten', async () => {
    listRequest().flush([QUOTES[0]]);
    create({ id: 900, author: 'Deleted later', text: 'Gone soon.' });
    create({ id: 901, author: 'RAM', text: 'Where are you now?' });
    http.match((r) => r.url === '/api/quotes');

    TestBed.resetTestingModule();
    setUp();
    listRequest().flush([QUOTES[0]]);
    http.expectOne('/api/quotes/901').flush({ id: 901, author: 'RAM', text: 'Where are you now?' });
    http.expectOne('/api/quotes/900').flush(null, answers.notFoundEmpty);
    await render();
    expect(hrefs()).toEqual(['/quotes/901', '/quotes/2']);

    store.refresh();
    listRequest().flush([QUOTES[0]]);
    http.expectOne('/api/quotes/901').flush({ id: 901, author: 'RAM', text: 'Where are you now?' });
    http.expectNone('/api/quotes/900');
  });

  it('create: the form is rendered inside the dashboard', async () => {
    listRequest().flush(paged(QUOTES));
    await render();
    expect(el().querySelector('app-create-quote form')).not.toBeNull();
  });

  // ---------------- delete ----------------

  it('delete: asks first, shows "Deleting…", then the card goes and the page reloads', async () => {
    listRequest().flush(paged(QUOTES));
    await render();
    const button = () => rows()[0].querySelector('.quote-row__delete') as HTMLButtonElement;
    const dialog = el().querySelector('dialog') as HTMLDialogElement;
    // jsdom has no showModal() / close().
    dialog.showModal = () => (dialog.open = true);
    dialog.close = () => (dialog.open = false);
    const [cancel, yes] = dialog.querySelectorAll('button');

    button().click();
    await render();
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('Are you sure you want to delete this quote?');
    expect(dialog.textContent).toContain('Seneca · #2');
    cancel.click();
    expect(dialog.open).toBe(false);
    http.expectNone({ method: 'DELETE', url: '/api/quotes/2' });

    button().click();
    yes.click();
    await render();
    expect(dialog.open).toBe(false);
    expect(button().textContent).toContain('Deleting…');
    expect(button().disabled).toBe(true);
    http.expectOne({ method: 'DELETE', url: '/api/quotes/2' }).flush(null, { status: 204, statusText: 'No Content' });
    await render();
    expect(hrefs()).toEqual(['/quotes/5', '/quotes/6']);
    listRequest().flush(paged(QUOTES.slice(1), 1, 16));
    await render();
    expect(text('.counts')).toContain('16 quotes');
  });

  it('delete: a 403 keeps the card and says why', async () => {
    listRequest().flush(paged(QUOTES));
    store.delete(5);
    http.expectOne({ method: 'DELETE', url: '/api/quotes/5' }).flush(null, { status: 403, statusText: 'Forbidden' });
    await render();
    expect(rows().length).toBe(3);
    expect(text('.delete-error')).toContain('Quote #5 was not deleted: you can only delete quotes you added.');
  });

  it('delete: a quote found by id leaves the search result too', async () => {
    listRequest().flush(paged(QUOTES));
    await search('42');
    http.expectOne('/api/quotes/42').flush({ id: 42, author: 'Seneca', text: 'Found by id.' });
    await render();
    expect(rows().length).toBe(1);

    store.delete(42);
    http.expectOne({ method: 'DELETE', url: '/api/quotes/42' }).flush(null, { status: 204, statusText: 'No Content' });
    listRequest().flush(paged(QUOTES));
    await render();
    expect(rows().length).toBe(0);
    expect(text('.list-panel [role="alert"]')).toContain('No quote #42');
  });

  // ---------------- contract checks ----------------

  it('contract: a list that is neither the paged envelope nor an array is an error', async () => {
    listRequest().flush({ data: QUOTES });
    await render();
    expect(text('.list-panel [role="alert"]')).toContain('an object with keys { data }');
  });

  it('contract: the day-11/12 plain array works too', async () => {
    listRequest().flush(Array.from({ length: PAGE_SIZE }, (_, i) => ({ ...QUOTES[i % 3], id: i + 1, createdAt: '2026-01-05T10:00:00Z' })));
    countRequest().flush([{ quoteCount: 1001 }]);
    await render();
    expect(rows().length).toBe(PAGE_SIZE);
    expect(text('.counts')).toContain('1001 quotes');
  });
});
