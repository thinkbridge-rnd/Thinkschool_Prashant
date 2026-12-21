import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { PagedQuotesResponse, Quote } from '../models/quote.model';
import { QuotesComponent } from './quotes.component';

// Same shape GET /api/quotes returns (QuotesApi.Contracts.PagedQuotesResponse).
function page(items: Quote[], totalCount = items.length): PagedQuotesResponse {
  return { page: 1, size: 10, totalCount, totalPages: Math.ceil(totalCount / 10), items };
}

const QUOTES: Quote[] = [
  { id: 1, author: 'Ada Lovelace', text: 'The more I study, the more insatiable I feel.' },
  { id: 2, author: 'Grace Hopper', text: 'The most dangerous phrase is: we have always done it this way.' },
  { id: 3, author: 'Alan Kay', text: 'The best way to predict the future is to invent it.' },
];

describe('QuotesComponent', () => {
  let fixture: ComponentFixture<QuotesComponent>;
  let component: QuotesComponent;
  let http: HttpTestingController;

  const el = () => fixture.nativeElement as HTMLElement;
  const cards = () => el().querySelectorAll('.quote-card');
  const expectRequest = () => http.expectOne((r) => r.url === '/api/quotes');

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [QuotesComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(QuotesComponent);
    component = fixture.componentInstance;
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('calls GET /api/quotes?page=1&size=10 and shows the loading state first', async () => {
    await fixture.whenStable();
    const req = expectRequest();
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('size')).toBe('10');
    expect(el().querySelector('[role="status"]')?.textContent).toContain('Loading quotes');
    req.flush(page(QUOTES));
  });

  it('reads items[] and totalCount from the paged envelope and renders one card per quote', async () => {
    expectRequest().flush(page(QUOTES, 42));
    await fixture.whenStable();
    expect(cards().length).toBe(3);
    expect(el().textContent).toContain('Grace Hopper');
    expect(el().querySelector('.counts')?.textContent).toContain('42');
  });

  it('filteredQuotes recomputes when searchTerm changes (author and text match)', async () => {
    expectRequest().flush(page(QUOTES));
    component.searchTerm.set('grace');
    await fixture.whenStable();
    expect(component.filteredQuotes().map((q) => q.id)).toEqual([2]);
    expect(cards().length).toBe(1);

    component.searchTerm.set('FUTURE'); // text match, case-insensitive
    await fixture.whenStable();
    expect(component.filteredQuotes().map((q) => q.id)).toEqual([3]);
  });

  it('filteredQuotes recomputes when quotes changes with the search term held fixed', async () => {
    expectRequest().flush(page(QUOTES));
    component.searchTerm.set('hopper');
    expect(component.filteredQuotes().length).toBe(1);

    component.quotes.set([...QUOTES, { id: 4, author: 'Hopper Fan', text: 'Debug it.' }]);
    await fixture.whenStable();
    expect(component.filteredQuotes().map((q) => q.id)).toEqual([2, 4]);
    expect(cards().length).toBe(2);
  });

  it('shows the @empty message when nothing matches', async () => {
    expectRequest().flush(page(QUOTES));
    component.searchTerm.set('zzz-no-match');
    await fixture.whenStable();
    expect(cards().length).toBe(0);
    expect(el().textContent).toContain('No quotes match');
  });

  it('shows the "no quotes yet" state when the API returns an empty page', async () => {
    expectRequest().flush(page([], 0));
    await fixture.whenStable();
    expect(cards().length).toBe(0);
    expect(el().textContent).toContain('No quotes yet');
  });

  it('shows an error when the API is unreachable, and recovers on retry', async () => {
    expectRequest().error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('Cannot reach the Quotes API');

    (el().querySelector('[role="alert"] button') as HTMLButtonElement).click();
    expectRequest().flush(page(QUOTES));
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')).toBeNull();
    expect(cards().length).toBe(3);
  });

  it('does not keep showing an old total after a refresh fails', async () => {
    expectRequest().flush(page(QUOTES, 7));
    await fixture.whenStable();
    expect(el().querySelector('.counts')?.textContent).toContain('7');

    component.loadQuotes();
    expectRequest().error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')).not.toBeNull();
    expect(el().querySelector('.counts')).toBeNull();
  });

  it('also reads the day-11/12 plain-array shape and labels the total as page-only', async () => {
    const day12Item = { ...QUOTES[0], createdAt: '2026-12-18T10:52:38.81', ownerId: '1' };
    expectRequest().flush([day12Item, QUOTES[1]]);
    await fixture.whenStable();
    expect(cards().length).toBe(2);
    expect(component.source()).toBe('list');
    expect(component.totalIsExact()).toBe(false);
    expect(el().querySelector('.counts')?.textContent).toContain('Quotes loaded');
    expect(el().querySelector('.quote-card__date')).not.toBeNull();
  });

  it('shows a format error (not "No quotes yet") for a body it cannot read, e.g. {}', async () => {
    // day-5/piece-1 returns a C# tuple, which System.Text.Json serializes as {}.
    expectRequest().flush({});
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain("format this dashboard can't read");
    expect(el().textContent).not.toContain('No quotes yet');
  });

  it('shows a format error when a quote is missing a field (e.g. text renamed to content)', async () => {
    expectRequest().flush(page([{ id: 9, author: 'X', content: 'renamed' } as unknown as Quote]));
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('quote #1 is missing');
  });

  it('authors() counts unique authors, and clicking a chip filters then clears', async () => {
    expectRequest().flush(page([...QUOTES, { id: 4, author: 'Grace Hopper', text: 'Ship it.' }]));
    await fixture.whenStable();
    expect(component.authors()[0]).toEqual({ name: 'Grace Hopper', count: 2 });
    expect(el().querySelector('.counts')?.textContent).toContain('Authors');

    const chip = () => el().querySelector('.chip') as HTMLButtonElement;
    chip().click();
    await fixture.whenStable();
    expect(component.searchTerm()).toBe('Grace Hopper');
    expect(cards().length).toBe(2);

    chip().click();
    await fixture.whenStable();
    expect(component.searchTerm()).toBe('');
    expect(cards().length).toBe(4);
  });

  it('maps the dev-proxy 500 (backend down, text/plain) to "not responding", not an API error', async () => {
    expectRequest().flush('', {
      status: 500,
      statusText: 'Internal Server Error',
      headers: { 'Content-Type': 'text/plain' },
    });
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('not responding');
  });

  it('reports a real API 500 (problem+json) as an API error', async () => {
    expectRequest().flush(
      { title: 'boom', status: 500 },
      { status: 500, statusText: 'Internal Server Error', headers: { 'Content-Type': 'application/problem+json' } },
    );
    await fixture.whenStable();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('returned 500');
  });

  it('Refresh cancels an in-flight request so a stale response cannot win', async () => {
    const first = expectRequest();
    component.loadQuotes();
    expect(first.cancelled).toBe(true);
    expectRequest().flush(page(QUOTES));
    await fixture.whenStable();
    expect(cards().length).toBe(3);
  });
});
