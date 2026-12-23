import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';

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
