import { HttpHeaders, provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { EnvironmentProviders, Provider } from '@angular/core';

import { API_INTERCEPTORS, RETRY_POLICY } from '../app/http/interceptors';

/** HttpClient with the app's real interceptors over a fake backend. No retries unless a test asks for them. */
export function provideApiTesting(retries = 0): (Provider | EnvironmentProviders)[] {
  return [
    provideHttpClient(withInterceptors(API_INTERCEPTORS)),
    provideHttpClientTesting(),
    { provide: RETRY_POLICY, useValue: { retries, baseDelayMs: 300 } },
  ];
}

const problem = new HttpHeaders({ 'Content-Type': 'application/problem+json' });

/** Response options matching what the API and the dev proxy really send (see contract-tests). */
export const answers = {
  badRequest: { status: 400, statusText: 'Bad Request', headers: problem },
  unauthorizedProblem: { status: 401, statusText: 'Unauthorized', headers: problem },
  unauthorizedEmpty: { status: 401, statusText: 'Unauthorized' },
  notFoundEmpty: { status: 404, statusText: 'Not Found' },
  /** ProblemDetails body, but labelled application/json: that is what ExceptionMiddleware really sends. */
  serverProblem: {
    status: 500,
    statusText: 'Internal Server Error',
    headers: new HttpHeaders({ 'Content-Type': 'application/json; charset=utf-8' }),
  },
  proxyDown: {
    status: 500,
    statusText: 'Internal Server Error',
    headers: new HttpHeaders({ 'Content-Type': 'text/plain' }),
  },
};
