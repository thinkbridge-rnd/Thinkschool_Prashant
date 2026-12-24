import { HttpErrorResponse } from '@angular/common/http';

/**
 * What went wrong, in the app's terms:
 *   unavailable   no usable answer: network down, gateway error, or the API is not running
 *   validation    400 ValidationProblemDetails (fieldErrors says which fields)
 *   unauthorized  401: wrong credentials, or no/expired/revoked token
 *   forbidden     403
 *   notFound      404
 *   rejected      any other 4xx
 *   server        5xx from the API itself
 *   unreadable    a 2xx whose body is not JSON (e.g. an HTML page from a wrong proxy target)
 */
export type AppErrorKind =
  | 'unavailable'
  | 'validation'
  | 'unauthorized'
  | 'forbidden'
  | 'notFound'
  | 'rejected'
  | 'server'
  | 'unreadable';

/** The only HTTP error the rest of the app sees: components never touch HttpErrorResponse. */
export class AppError extends Error {
  override readonly name = 'AppError';

  constructor(
    readonly kind: AppErrorKind,
    readonly status: number,
    /** Safe to show to the user as is. */
    readonly userMessage: string,
    /** ValidationProblemDetails.errors, e.g. { author: ['Author is required.'] }. Empty for other kinds. */
    readonly fieldErrors: Readonly<Record<string, readonly string[]>> = {},
    options?: ErrorOptions,
  ) {
    super(userMessage, options);
  }
}

/**
 * Maps a failed response to an AppError. The API's answers are not uniform (see contract-tests):
 * most 4xx are problem+json, but a 404 and a missing-token 401 have an EMPTY body, so every
 * status needs its own fallback text.
 */
export function toAppError(response: HttpErrorResponse): AppError {
  const { status } = response;
  const problem = readProblem(response.error);
  const make = (kind: AppErrorKind, message: string, fieldErrors?: Record<string, string[]>) =>
    new AppError(kind, status, message, fieldErrors, { cause: response });

  if (isUnavailable(response)) {
    return make('unavailable', 'The Quotes API is not responding. Check that it is running, then try again.');
  }
  if (status >= 200 && status < 300) {
    return make('unreadable', 'The Quotes API sent an answer this app can’t read.');
  }
  if (status >= 500) {
    // No API title here: a 5xx title describes the server's internals, not something the user can fix.
    return make('server', `The Quotes API returned ${status}: something went wrong on the server. Please try again later.`);
  }

  switch (status) {
    case 400: {
      const messages = Object.values(problem.errors).flat();
      return make(
        'validation',
        messages.length > 0 ? messages.join(' ') : (problem.title ?? 'The request was not valid.'),
        problem.errors,
      );
    }
    case 401:
      return make('unauthorized', problem.title ?? 'You are not signed in, or your session has ended. Please sign in again.');
    case 403:
      return make('forbidden', problem.title ?? 'Your account is not allowed to do this.');
    case 404:
      return make('notFound', problem.title ?? 'That item was not found.');
    default:
      return make('rejected', problem.title ?? `The Quotes API did not accept the request (${status}).`);
  }
}

/**
 * True when the API itself never answered, so trying again can help.
 * With the API stopped, the `ng serve` proxy answers 500 text/plain. The API's own 500 is JSON, but labelled
 * application/json, NOT problem+json (WriteAsJsonAsync overwrites the header), so only look for "json".
 */
export function isUnavailable(response: HttpErrorResponse): boolean {
  if (response.status === 500) {
    return !(response.headers.get('Content-Type') ?? '').includes('json');
  }
  return [0, 502, 503, 504].includes(response.status);
}

/** Reads ProblemDetails / ValidationProblemDetails defensively: the body may be null, text or anything else. */
function readProblem(body: unknown): { title?: string; errors: Record<string, string[]> } {
  if (typeof body !== 'object' || body === null) return { errors: {} };

  const title = 'title' in body && typeof body.title === 'string' ? body.title : undefined;
  const errors: Record<string, string[]> = {};
  if ('errors' in body && typeof body.errors === 'object' && body.errors !== null) {
    for (const [field, messages] of Object.entries(body.errors)) {
      if (!Array.isArray(messages)) continue;
      const texts = messages.filter((message): message is string => typeof message === 'string');
      if (texts.length > 0) errors[field] = texts;
    }
  }
  return { title, errors };
}
