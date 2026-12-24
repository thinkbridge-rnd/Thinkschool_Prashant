import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import axe from 'axe-core';

import loginRejected from '../../testing/contract/login-rejected.401.json';
import emptyPage from '../../testing/contract/quotes-empty-page.json';
import { answers, provideApiTesting } from '../../testing/http-testing';
import { routes } from '../app.routes';

const TOKENS = { access_token: 'access-1', refresh_token: 'refresh-1', expires_in: 900 };

describe('sign in and sign out (real routes, guards and interceptors)', () => {
  let harness: RouterTestingHarness;
  let http: HttpTestingController;

  const el = () => harness.fixture.nativeElement as HTMLElement;
  const url = () => TestBed.inject(Router).url;
  const input = (id: string) => el().querySelector(`#${id}`) as HTMLInputElement;
  const render = async () => {
    await new Promise((resolve) => setTimeout(resolve)); // submit() and navigation are promise chains
    await harness.fixture.whenStable();
  };

  beforeEach(async () => {
    sessionStorage.clear();
    await start();
  });

  afterEach(() => http.verify());

  /** Boots the app; called again after TestBed.resetTestingModule() it acts as a page reload. */
  async function start(): Promise<void> {
    TestBed.configureTestingModule({
      providers: [provideRouter(routes, withComponentInputBinding()), ...provideApiTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
  }

  async function submit(email: string, password: string): Promise<void> {
    for (const [id, value] of [['login-email', email], ['login-password', password]]) {
      input(id).value = value;
      input(id).dispatchEvent(new Event('input'));
    }
    (el().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await render();
  }

  async function signIn(): Promise<void> {
    await harness.navigateByUrl('/login');
    await submit('reader@example.com', 'correct');
    http.expectOne('/api/auth/login').flush(TOKENS);
    await render();
    http.expectOne((r) => r.url === '/api/quotes').flush(emptyPage);
    await render();
  }

  it('/quotes without a session goes to /login and requests nothing', async () => {
    await harness.navigateByUrl('/quotes');
    expect(url()).toBe('/login?returnUrl=%2Fquotes');
  });

  it('good credentials: posts { email, password }, then opens /quotes with the token attached', async () => {
    await harness.navigateByUrl('/login');
    await submit('  reader@example.com ', ' pass word ');
    const login = http.expectOne('/api/auth/login');
    expect(login.request.body).toEqual({ email: 'reader@example.com', password: ' pass word ' }); // password untouched
    expect(el().querySelector('button')?.textContent).toContain('Signing in…');
    login.flush(TOKENS);
    await render();

    expect(url()).toBe('/quotes');
    const list = http.expectOne((r) => r.url === '/api/quotes');
    expect(list.request.headers.get('Authorization')).toBe('Bearer access-1');
    list.flush(emptyPage);
    await render();
    expect(el().textContent).toContain('Signed in as reader@example.com');
  });

  it('bad credentials: shows the API’s message, stays on /login, and a second try works', async () => {
    await harness.navigateByUrl('/login');
    await submit('reader@example.com', 'wrong');
    http.expectOne('/api/auth/login').flush(loginRejected, answers.unauthorizedProblem);
    await render();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('Invalid email or password.');
    expect(url()).toBe('/login'); // not ?reason=expired
    await expectNoAxeViolations();

    await submit('reader@example.com', 'correct');
    expect(el().querySelector('[role="alert"]')?.textContent?.trim()).toBe('');
    http.expectOne('/api/auth/login').flush(TOKENS);
    await render();
    expect(url()).toBe('/quotes');
    http.expectOne((r) => r.url === '/api/quotes').flush(emptyPage);
  });

  it('a wrong password on the :5158 API (401, empty body) does not say the session has ended', async () => {
    await harness.navigateByUrl('/login');
    await submit('reader@example.com', 'wrong');
    http.expectOne('/api/auth/login').flush(null, answers.unauthorizedEmpty);
    await render();
    expect(el().querySelector('[role="alert"]')?.textContent?.trim()).toBe('Invalid email or password.');
  });

  it('after sign-in, opens returnUrl', async () => {
    await harness.navigateByUrl('/quotes/2');
    expect(url()).toBe('/login?returnUrl=%2Fquotes%2F2');
    await submit('reader@example.com', 'correct');
    http.expectOne('/api/auth/login').flush(TOKENS);
    await render();
    expect(url()).toBe('/quotes/2');
    http.expectOne('/api/quotes/2').flush({ id: 2, author: 'A', text: 'T' });
  });

  it.each(['https://evil.example', '//evil.example', '/\\evil.example', '/quotes/(', 'quotes/2'])(
    'ignores an unsafe or unreadable returnUrl: %s',
    async (returnUrl) => {
      await harness.navigateByUrl(`/login?returnUrl=${encodeURIComponent(returnUrl)}`);
      await submit('reader@example.com', 'correct');
      http.expectOne('/api/auth/login').flush(TOKENS);
      await render();
      expect(url()).toBe('/quotes');
      http.expectOne((r) => r.url === '/api/quotes').flush(emptyPage);
    },
  );

  it('empty fields: shows both errors, focuses the first, sends nothing', async () => {
    await harness.navigateByUrl('/login');
    await submit('', '');
    http.expectNone('/api/auth/login');
    expect(el().textContent).toContain('Email is required.');
    expect(el().textContent).toContain('Password is required.');
    expect(document.activeElement).toBe(input('login-email'));
    await expectNoAxeViolations();
  });

  it('API down: says so', async () => {
    await harness.navigateByUrl('/login');
    await submit('reader@example.com', 'correct');
    http.expectOne('/api/auth/login').flush('proxy error', answers.proxyDown);
    await render();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('not responding');
  });

  it('contract: camelCase tokens are an error, not a session with an undefined token', async () => {
    await harness.navigateByUrl('/login');
    await submit('reader@example.com', 'correct');
    http.expectOne('/api/auth/login').flush({ accessToken: 'a', refreshToken: 'r', expiresIn: 900 });
    await render();
    expect(url()).toBe('/login');
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('can’t read');
  });

  it('sign out: revokes the session in the API, returns to /login, and /quotes is closed again', async () => {
    await signIn();
    (el().querySelector('.sign-out') as HTMLButtonElement).click();
    const logout = http.expectOne('/api/auth/logout');
    expect(logout.request.body).toEqual({ refresh_token: 'refresh-1' });
    logout.flush(null, { status: 204, statusText: 'No Content' });
    await render();
    expect(url()).toBe('/login');
    expect(sessionStorage.length).toBe(0);

    await harness.navigateByUrl('/quotes');
    expect(url()).toBe('/login?returnUrl=%2Fquotes');
  });

  it('sign out works even when the API is down', async () => {
    await signIn();
    (el().querySelector('.sign-out') as HTMLButtonElement).click();
    http.expectOne('/api/auth/logout').flush('proxy error', answers.proxyDown);
    await render();
    expect(url()).toBe('/login');
  });

  it('a revoked session: the next POST’s 401 leads to /login with an explanation', async () => {
    await signIn();
    const form = el().querySelector('app-create-quote form') as HTMLFormElement;
    for (const control of form.querySelectorAll<HTMLInputElement | HTMLTextAreaElement>('input, textarea')) {
      control.value = 'x';
      control.dispatchEvent(new Event('input'));
    }
    form.dispatchEvent(new Event('submit', { cancelable: true }));
    await render();
    http.expectOne({ method: 'POST', url: '/api/quotes' }).flush(null, answers.unauthorizedEmpty);
    await render();
    expect(url()).toBe('/login?reason=expired');
    expect(el().textContent).toContain('Your session has ended.');
  });

  it('reload: a stored session is restored, an expired one is not', async () => {
    await signIn();
    TestBed.resetTestingModule();
    await start();
    await harness.navigateByUrl('/login');
    expect(url()).toBe('/quotes'); // still signed in
    http.expectOne((r) => r.url === '/api/quotes').flush(emptyPage);

    const key = sessionStorage.key(0) as string;
    const stored = JSON.parse(sessionStorage.getItem(key) as string) as object;
    sessionStorage.setItem(key, JSON.stringify({ ...stored, expiresAt: Date.now() - 1 }));
    TestBed.resetTestingModule();
    await start();
    await harness.navigateByUrl('/quotes');
    expect(url()).toBe('/login?returnUrl=%2Fquotes');
  });

  async function expectNoAxeViolations(): Promise<void> {
    // color-contrast needs real layout, which jsdom doesn't have.
    const result = await axe.run(el(), { rules: { 'color-contrast': { enabled: false } } });
    expect(result.violations.map((violation) => violation.id)).toEqual([]);
  }
});
