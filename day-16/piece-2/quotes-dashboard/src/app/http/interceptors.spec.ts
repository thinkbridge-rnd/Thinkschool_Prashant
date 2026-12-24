import { HttpClient } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';

import createInvalid from '../../testing/contract/create-invalid.400.json';
import invalidPaging from '../../testing/contract/quotes-invalid-paging.400.json';
import quotesPage from '../../testing/contract/quotes-page.json';
import { answers, provideApiTesting } from '../../testing/http-testing';
import { AuthService } from '../auth/auth.service';
import { AppError } from './app-error';

const LIST = '/api/quotes?page=1&size=2';

describe('functional interceptors', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers();
    vi.spyOn(Math, 'random').mockReturnValue(0); // no jitter: exact delays
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: provideApiTesting(2) });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  afterEach(() => {
    backend.verify();
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  function signIn(token = 'token-1'): void {
    auth.login('reader@example.com', 'pw').subscribe();
    backend.expectOne('/api/auth/login').flush({ access_token: token, refresh_token: 'refresh-1', expires_in: 900 });
  }

  function capture(url: string, method = 'GET', body?: unknown): { value?: unknown; error?: unknown } {
    const result: { value?: unknown; error?: unknown } = {};
    http.request(method, url, { body }).subscribe({
      next: (value) => (result.value = value),
      error: (error: unknown) => (result.error = error),
    });
    return result;
  }

  // ---------- auth header ----------

  it('auth: adds the bearer token to API requests, and none when signed out', () => {
    capture(LIST);
    expect(backend.expectOne(LIST).request.headers.has('Authorization')).toBe(false);

    signIn();
    capture(LIST);
    expect(backend.expectOne(LIST).request.headers.get('Authorization')).toBe('Bearer token-1');
  });

  it('auth: never sends the token to another origin or to /api/auth/*', () => {
    signIn();
    for (const url of ['https://example.com/api/quotes', '//example.com/api/quotes', '/api/auth/login']) {
      capture(url);
      expect(backend.expectOne(url).request.headers.has('Authorization'), url).toBe(false);
    }
  });

  it('auth: a 401 for the current token ends the session and goes to the login page', () => {
    signIn();
    const result = capture('/api/quotes', 'POST', {});
    backend.expectOne('/api/quotes').flush(null, answers.unauthorizedEmpty);

    expect(auth.isSignedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { reason: 'expired' } });
    expect((result.error as AppError).kind).toBe('unauthorized');
  });

  it('auth: a late 401 for an OLD token does not sign out the new session', () => {
    signIn('old');
    capture('/api/quotes', 'POST', {});
    const slow = backend.expectOne('/api/quotes');
    signIn('new');
    slow.flush(null, answers.unauthorizedEmpty);

    expect(auth.accessToken()).toBe('new');
    expect(navigate).not.toHaveBeenCalled();
  });

  // ---------- retry ----------

  it('retry: a GET is retried after 300 ms, then 600 ms, and the caller only sees the success', () => {
    const result = capture(LIST);
    backend.expectOne(LIST).flush('proxy error', answers.proxyDown);

    vi.advanceTimersByTime(299);
    backend.expectNone(LIST);
    vi.advanceTimersByTime(1);
    backend.expectOne(LIST).error(new ProgressEvent('error')); // status 0

    vi.advanceTimersByTime(599);
    backend.expectNone(LIST);
    vi.advanceTimersByTime(1);
    backend.expectOne(LIST).flush(quotesPage);

    expect(result).toEqual({ value: quotesPage });
  });

  it('retry: gives up after 3 attempts with one AppError', () => {
    const result = capture(LIST);
    for (const wait of [300, 600, 60_000]) {
      backend.expectOne(LIST).flush('', { status: 503, statusText: 'Service Unavailable' });
      expect(result.error === undefined).toBe(wait !== 60_000);
      vi.advanceTimersByTime(wait);
    }
    expect((result.error as AppError).kind).toBe('unavailable');
  });

  it('retry: unsubscribing during the wait cancels the retry (changing page must not refetch the old one)', () => {
    const subscription = http.get(LIST).subscribe({ error: () => undefined });
    backend.expectOne(LIST).flush('', { status: 503, statusText: 'Service Unavailable' });
    subscription.unsubscribe();
    vi.advanceTimersByTime(60_000);
    backend.expectNone(LIST);
  });

  it.each(['POST', 'PATCH', 'PUT', 'DELETE'])('retry: %s is never retried', (method) => {
    const result = capture('/api/quotes', method, {});
    backend.expectOne('/api/quotes').flush('', { status: 503, statusText: 'Service Unavailable' });
    vi.advanceTimersByTime(60_000);
    backend.expectNone('/api/quotes');
    expect(result.error).toBeInstanceOf(AppError);
  });

  it.each([
    ['400', invalidPaging, answers.badRequest],
    ['404', null, answers.notFoundEmpty],
    ['the API’s own 500', { title: 'An unexpected error occurred.', status: 500 }, answers.serverProblem],
  ])('retry: %s is not retried, the answer would be the same', (_name, body, answer) => {
    const result = capture(LIST);
    backend.expectOne(LIST).flush(body, answer);
    vi.advanceTimersByTime(60_000);
    backend.expectNone(LIST);
    expect(result.error).toBeInstanceOf(AppError);
  });

  // ---------- ProblemDetails -> AppError ----------

  function errorFor(body: string | object | null, answer: { status: number; statusText: string }): AppError {
    const result = capture('/api/quotes', 'POST', {}); // POST: no retry in the way
    backend.expectOne('/api/quotes').flush(body, answer);
    expect(result.error).toBeInstanceOf(AppError);
    return result.error as AppError;
  }

  it('error: a 400 ValidationProblemDetails keeps its per-field messages', () => {
    const error = errorFor(createInvalid, answers.badRequest);
    expect(error.kind).toBe('validation');
    expect(error.fieldErrors).toEqual(createInvalid.errors);
    expect(error.userMessage).toBe('Author is required. Text is required.');
  });

  it('error: EMPTY 401 and 404 bodies still get a friendly message', () => {
    expect(errorFor(null, answers.unauthorizedEmpty).userMessage).toContain('Please sign in again');
    expect(errorFor(null, answers.notFoundEmpty).userMessage).toBe('That item was not found.');
  });

  it('error: malformed problem bodies do not break the mapping', () => {
    for (const body of ['<html>', [], { errors: null }, { errors: { author: 'not an array' } }, { title: 42 }]) {
      const error = errorFor(body, answers.badRequest);
      expect(error.userMessage).toBe('The request was not valid.');
      expect(error.fieldErrors).toEqual({});
    }
  });

  it('error: a 5xx never shows the server’s title', () => {
    const error = errorFor({ title: 'SqlException at Quotes', status: 500 }, answers.serverProblem);
    expect(error.kind).toBe('server');
    expect(error.userMessage).not.toContain('SqlException');
  });
});
