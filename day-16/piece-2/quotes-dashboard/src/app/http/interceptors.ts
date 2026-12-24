import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { InjectionToken, inject } from '@angular/core';
import { catchError, retry, throwError, timer } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import { isUnavailable, toAppError } from './app-error';

export interface RetryPolicy {
  /** Extra attempts after the first one. */
  retries: number;
  /** Wait before the first retry; doubles each time. */
  baseDelayMs: number;
}

export const RETRY_POLICY = new InjectionToken<RetryPolicy>('RETRY_POLICY', {
  providedIn: 'root',
  factory: () => ({ retries: 2, baseDelayMs: 300 }),
});

/**
 * Adds "Authorization: Bearer ..." to our own API's requests.
 * Never to another origin (that would leak the token), and not to /api/auth/*: login and logout are
 * anonymous, and a 401 from login means "wrong password", not "session ended".
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.accessToken();
  if (token === null || !req.url.startsWith('/api/') || req.url.startsWith('/api/auth/')) {
    return next(req);
  }

  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } })).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        auth.sessionRejected(token);
      }
      return throwError(() => error);
    }),
  );
};

/**
 * Retries GET/HEAD with exponential backoff (300 ms, 600 ms, plus up to 20% jitter), and only when the
 * API never answered. Not POST: the first attempt may have been saved, so a retry could add the quote
 * twice. Not 4xx or the API's own 500: the same request would get the same answer.
 */
export const retryInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.method !== 'GET' && req.method !== 'HEAD') {
    return next(req);
  }

  const { retries, baseDelayMs } = inject(RETRY_POLICY);
  return next(req).pipe(
    retry({
      count: retries,
      delay: (error: unknown, attempt) =>
        error instanceof HttpErrorResponse && isUnavailable(error)
          ? timer(baseDelayMs * 2 ** (attempt - 1) * (1 + Math.random() * 0.2))
          : throwError(() => error),
    }),
  );
};

/** Turns every HttpErrorResponse into a typed AppError. */
export const errorInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(
    catchError((error: unknown) =>
      throwError(() => (error instanceof HttpErrorResponse ? toAppError(error) : error)),
    ),
  );

/**
 * Order matters. Requests go top to bottom, responses bottom to top:
 * auth and retry must see the raw HttpErrorResponse, so the mapping comes last on the way back,
 * and only once the retries are used up.
 */
export const API_INTERCEPTORS = [errorInterceptor, retryInterceptor, authInterceptor];
