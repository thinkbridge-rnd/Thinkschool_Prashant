import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';

import list5158 from '../../testing/contract/api-5158-list.json';
import quote from '../../testing/contract/quote.json';
import emptyPage from '../../testing/contract/quotes-empty-page.json';
import quotesPage from '../../testing/contract/quotes-page.json';
import { provideApiTesting } from '../../testing/http-testing';
import { QuoteService } from './quote.service';

/** The service against the bodies recorded from the real API by contract-tests. */
describe('QuoteService reads the recorded Week-1 contract', () => {
  let service: QuoteService;
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: provideApiTesting() });
    service = TestBed.inject(QuoteService);
    http = TestBed.inject(HttpTestingController);
  });

  it('GET /api/quotes?page=1&size=2', async () => {
    const page = firstValueFrom(service.getQuotes(1, 2));
    http.expectOne('/api/quotes?page=1&size=2').flush(quotesPage);
    expect(await page).toMatchObject({ ...quotesPage, source: 'paged' });
  });

  it('the :5158 plain array: keeps id and ownerId, and marks createdAt as UTC', async () => {
    const page = firstValueFrom(service.getQuotes(1, 2));
    http.expectOne('/api/quotes?page=1&size=2').flush(list5158);
    const { items, source } = await page;
    expect(source).toBe('list');
    expect(items[0]).toEqual({ ...list5158[0], createdAt: `${list5158[0].createdAt}Z` });
  });

  it('countQuotes adds up quoteCount from GET /api/quotes/authors', async () => {
    const total = firstValueFrom(service.countQuotes());
    http.expectOne('/api/quotes/authors').flush([
      { authorId: 1, author: 'A', quoteCount: 10 },
      { authorId: 2, author: 'B', quoteCount: 3 },
    ]);
    expect(await total).toBe(13);
  });

  it('DELETE /api/quotes/{id} succeeds on the empty 204', async () => {
    const deleted = firstValueFrom(service.deleteQuote(7), { defaultValue: undefined });
    http.expectOne({ method: 'DELETE', url: '/api/quotes/7' }).flush(null, { status: 204, statusText: 'No Content' });
    expect(await deleted).toBeFalsy();
  });

  it('a page past the end is empty, not an error', async () => {
    const page = firstValueFrom(service.getQuotes(99, 2));
    http.expectOne('/api/quotes?page=99&size=2').flush(emptyPage);
    expect((await page).items).toEqual([]);
  });

  it('POST /api/quotes sends { author, text } and reads the 201 body', async () => {
    const created = firstValueFrom(service.createQuote({ author: quote.author, text: quote.text }));
    const request = http.expectOne('/api/quotes');
    expect(request.request.body).toEqual({ author: quote.author, text: quote.text });
    request.flush(quote, { status: 201, statusText: 'Created' });
    expect(await created).toMatchObject(quote);
  });
});
