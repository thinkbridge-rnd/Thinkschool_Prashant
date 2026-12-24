import { AppError } from '../http/app-error';
import { CreateQuoteRequest } from '../models/quote.model';
import { UnexpectedResponseShapeError } from '../services/quote.service';

/** Error messages for POST /api/quotes. The HTTP details are already mapped by errorInterceptor. */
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
  if (!(error instanceof AppError)) {
    return fail('Something went wrong while saving the quote. It was not sent.');
  }

  switch (error.kind) {
    case 'validation': {
      const fieldErrors: CreateFailure['fieldErrors'] = {};
      const other: string[] = [];
      for (const [key, messages] of Object.entries(error.fieldErrors)) {
        const field = FIELD_ORDER.find((name) => name === key.toLowerCase());
        if (field) {
          fieldErrors[field] = messages[0];
        } else {
          other.push(...messages); // e.g. "owner": a problem with the signed-in user, not the form
        }
      }
      if (other.length > 0) return fail(other.join(' '), fieldErrors);
      return Object.keys(fieldErrors).length > 0
        ? fail('Fix the highlighted fields and try again.', fieldErrors)
        : fail(error.userMessage);
    }
    case 'unauthorized':
    case 'forbidden':
    case 'rejected':
      return fail(`${error.userMessage} Your quote was not saved.`);
    default:
      // The request may have reached the API before the answer was lost, and POST is never retried.
      return fail(`${error.userMessage} Your quote may not have been saved: check the list before trying again.`);
  }
}
