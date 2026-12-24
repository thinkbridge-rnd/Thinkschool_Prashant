import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';

import list from '../../testing/contract/api-5158-list.json';
import { answers, provideApiTesting } from '../../testing/http-testing';
import { routes } from '../app.routes';
import { AuthService } from '../auth/auth.service';
import { parseQuoteId } from '../quotes/quote-view';

const [FIRST, SECOND] = list; // recorded from GET http://localhost:5158/api/quotes?page=1&size=2
const TOKENS = { access_token: 'access-1', refresh_token: 'refresh-1', expires_in: 900 };

describe('/quotes/:id (real routes, guard and interceptors)', () => {
  let harness: RouterTestingHarness;
  let http: HttpTestingController;

  const el = () => harness.fixture.nativeElement as HTMLElement;
  const alert = () => el().querySelector('[role="alert"]')?.textContent ?? '';
  const panel = () => el().querySelector('main .panel') as HTMLElement;

  beforeEach(async () => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter(routes, withComponentInputBinding()), ...provideApiTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => http.verify());

  function signIn(): void {
    TestBed.inject(AuthService).login('reader@example.com', 'correct').subscribe();
    http.expectOne('/api/auth/login').flush(TOKENS);
  }

  it('signed out: redirects to /login with the requested URL, and requests nothing', async () => {
    await harness.navigateByUrl('/quotes/2?from=mail');
    const url = TestBed.inject(Router).parseUrl(TestBed.inject(Router).url);
    expect(url.root.children['primary'].segments.join('/')).toBe('login');
    expect(url.queryParams).toEqual({ returnUrl: '/quotes/2?from=mail' });
  });

  it('signed in: shows loading, then the quote from GET /api/quotes/{id}', async () => {
    signIn();
    await harness.navigateByUrl('/quotes/1');
    expect(el().querySelector('[role="status"]')?.textContent).toContain('Loading quote #1');
    const request = http.expectOne('/api/quotes/1');
    expect(request.request.headers.get('Authorization')).toBe('Bearer access-1');
    request.flush(FIRST);
    await harness.fixture.whenStable();
    expect(el().querySelector('.detail__text')?.textContent).toBe(FIRST.text);
    const facts = [...el().querySelectorAll('.facts > div')].map((fact) =>
      [...fact.children].map((part) => part.textContent?.trim()),
    );
    expect(facts.map(([label]) => label)).toEqual(['Quote ID', 'Name', 'Owner', 'Created']);
    expect(facts.slice(0, 3).map(([, value]) => value)).toEqual(['#1', FIRST.author, FIRST.ownerId]);
    expect(facts[3][1]).toContain('2026');
  });

  it('/quotes/1 to /quotes/2 cancels the first request and loads the second', async () => {
    signIn();
    await harness.navigateByUrl('/quotes/1');
    const slow = http.expectOne('/api/quotes/1');
    await harness.navigateByUrl('/quotes/2');
    expect(slow.cancelled).toBe(true);
    http.expectOne('/api/quotes/2').flush(SECOND);
    await harness.fixture.whenStable();
    expect(el().querySelector('.detail__text')?.textContent).toBe(SECOND.text);
  });

  it('an invalid id says so and never reaches the API', async () => {
    signIn();
    for (const id of ['abc', '0', '-3', '1.5', '9007199254740993']) {
      await harness.navigateByUrl(`/quotes/${id}`);
      expect(alert(), id).toContain('Invalid quote id');
    }
    http.expectNone((r) => r.url.startsWith('/api/quotes'));
  });

  it('404 (empty body) says "not found"', async () => {
    signIn();
    await harness.navigateByUrl('/quotes/999999');
    http.expectOne('/api/quotes/999999').flush(null, answers.notFoundEmpty);
    await harness.fixture.whenStable();
    expect(alert()).toContain('Quote not found');
    expect(el().querySelector('button')).toBeNull(); // trying again can't help
  });

  it('another error offers Try again, which asks for the same id', async () => {
    signIn();
    await harness.navigateByUrl('/quotes/1');
    http.expectOne('/api/quotes/1').flush('proxy error', answers.proxyDown);
    await harness.fixture.whenStable();
    expect(alert()).toContain('not responding');
    (el().querySelector('main button') as HTMLButtonElement).click();
    http.expectOne('/api/quotes/1').flush(FIRST);
    await harness.fixture.whenStable();
    expect(el().querySelector('.detail__text')?.textContent).toBe(FIRST.text);
  });

  it('contract: "quoteId" instead of "id" is an error, not a blank page', async () => {
    signIn();
    await harness.navigateByUrl('/quotes/1');
    const { id, ...rest } = FIRST;
    http.expectOne('/api/quotes/1').flush({ quoteId: id, ...rest });
    await harness.fixture.whenStable();
    expect(alert()).toContain('missing id (number)');
  });

  it('the list card links to /quotes/{id} and shares a transition name with the detail panel', async () => {
    signIn();
    await harness.navigateByUrl('/quotes');
    http.expectOne((r) => r.url === '/api/quotes').flush(list);
    await harness.fixture.whenStable();
    const cards = [...el().querySelectorAll<HTMLElement>('.quote-item')];
    const names = cards.map((card) => card.style.getPropertyValue('view-transition-name'));
    expect(names).toEqual(['quote-1', 'quote-2']);
    expect(cards[0].querySelector('a')?.getAttribute('href')).toBe('/quotes/1');

    await harness.navigateByUrl('/quotes/1');
    expect(panel().style.getPropertyValue('view-transition-name')).toBe('quote-1'); // while still loading
    http.expectOne('/api/quotes/1').flush(FIRST);
  });

  it('back to the list: the cards are there at once, refreshed in the background', async () => {
    signIn();
    await harness.navigateByUrl('/quotes');
    http.expectOne((r) => r.url === '/api/quotes').flush(list);
    await harness.navigateByUrl('/quotes/1');
    http.expectOne('/api/quotes/1').flush(FIRST);

    await harness.navigateByUrl('/quotes');
    expect(el().querySelector('.quote-row__id')?.textContent).toBe('#1'); // before any answer
    http.expectOne((r) => r.url === '/api/quotes').flush([]);
    await harness.fixture.whenStable();
    expect(el().textContent).toContain('No quotes yet');
  });
});

describe('parseQuoteId', () => {
  it('accepts positive safe integers in plain digits only', () => {
    expect(parseQuoteId('1')).toBe(1);
    expect(parseQuoteId('9007199254740991')).toBe(Number.MAX_SAFE_INTEGER);
    for (const bad of [null, '', ' 5', '+5', '05', '0', '-1', '1.0', '1e3', '0x5', 'abc', '9007199254740992']) {
      expect(parseQuoteId(bad), String(bad)).toBeNull();
    }
  });
});
