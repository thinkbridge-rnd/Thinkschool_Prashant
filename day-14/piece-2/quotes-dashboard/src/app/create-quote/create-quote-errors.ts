import { HttpErrorResponse } from '@angular/common/http';

import { CreateQuoteRequest } from '../models/quote.model';
import { UnexpectedResponseShapeError } from '../services/quote.service';

/**
 * Error mapping for POST /api/quotes. Unchanged from the reactive-forms
 * version (day-14/piece-1), moved out of the component so the Signal Forms diff stays readable.
 */
export type QuoteField = keyof CreateQuoteRequest;

/** Same order as the DOM / tab order. */
export const FIELD_ORDER: readonly QuoteField[] = ['author', 'text'];

export interface CreateFailure {
  message: string;
  fieldErrors: Partial<Record<QuoteField, string>>;
}

/** Turns a failed POST /api/quotes into a form-level message plus any per-field messages. */
export function describeCreateError(error: unknown): CreateFailure {
  const fail = (message: string, fieldErrors: CreateFailure['fieldErrors'] = {}): CreateFailure => ({
    message,
    fieldErrors,
  });

  if (error instanceof UnexpectedResponseShapeError) {
    return fail(
      `The API answered, but not with the quote this app expected: ${error.message} ` +
        'The quote may have been saved. Refresh the list before trying again.',
    );
  }
  if (!(error instanceof HttpErrorResponse)) {
    return fail('Something went wrong while saving the quote. It was not sent.');
  }

  switch (error.status) {
    case 0:
      return fail('Cannot reach the Quotes API. Start the API, then try again.');
    case 400: {
      const errors = validationErrors(error);
      const fieldErrors: CreateFailure['fieldErrors'] = {};
      const other: string[] = [];
      for (const [key, messages] of Object.entries(errors)) {
        const field = FIELD_ORDER.find((name) => name === key.toLowerCase());
        if (field) {
          fieldErrors[field] = messages[0];
        } else {
          other.push(...messages); // e.g. "owner": a problem with the signed-in user, not the form
        }
      }
      const summary =
        other.length > 0
          ? `The API rejected the quote: ${other.join(' ')}`
          : Object.keys(fieldErrors).length > 0
            ? 'The API rejected the quote. Fix the highlighted fields and try again.'
            : 'The API rejected the request (400).';
      return fail(summary, fieldErrors);
    }
    case 401:
      return fail(
        'Not signed in (401). The Quotes API only accepts new quotes with a token that has the ' +
          'quotes.write scope. Your quote was not saved.',
      );
    case 403:
      return fail(
        `Not allowed (403): ${problemTitle(error) ?? 'this token cannot create quotes'}. Your quote was not saved.`,
      );
  }

  // API down behind the dev proxy: the proxy answers 500 text/plain. A real ASP.NET Core 500 is problem+json.
  const fromProxy = !(error.headers?.get('Content-Type') ?? '').includes('json');
  if (error.status === 502 || error.status === 504 || (error.status === 500 && fromProxy)) {
    return fail('The Quotes API is not responding. Start the API, then try again.');
  }
  return fail(
    `The Quotes API returned ${error.status} ${error.statusText}. ` +
      'The quote may not have been saved: check the list before trying again.',
  );
}

/** ASP.NET Core ValidationProblem: { errors: { field: [message, ...] } }. */
function validationErrors(error: HttpErrorResponse): Record<string, string[]> {
  const body: unknown = error.error;
  if (typeof body !== 'object' || body === null || !('errors' in body)) return {};
  const errors: unknown = body.errors;
  if (typeof errors !== 'object' || errors === null) return {};
  const result: Record<string, string[]> = {};
  for (const [key, messages] of Object.entries(errors)) {
    if (Array.isArray(messages)) {
      const strings = messages.filter((m): m is string => typeof m === 'string');
      if (strings.length > 0) result[key] = strings;
    }
  }
  return result;
}

/** ProblemDetails.title, e.g. "Quotes can only be created on behalf of a user." */
function problemTitle(error: HttpErrorResponse): string | null {
  const body: unknown = error.error;
  if (typeof body === 'object' && body !== null && 'title' in body && typeof body.title === 'string') {
    return body.title.replace(/\.$/, '');
  }
  return null;
}
