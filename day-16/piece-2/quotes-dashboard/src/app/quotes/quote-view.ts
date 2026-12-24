import { AppError } from '../http/app-error';
import { UnexpectedResponseShapeError } from '../services/quote.service';

/** View helpers shared by the quotes list and the quote detail page. */

export function initials(name: string): string {
  const parts = name.replace(/\./g, ' ').split(/\s+/).filter(Boolean);
  const letters = parts.length > 1 ? parts[0][0] + parts[parts.length - 1][0] : (parts[0] ?? '?').slice(0, 2);
  return letters.toUpperCase();
}

/** Stable colour per author. */
export function avatarHue(name: string): number {
  let hash = 0;
  for (const char of name) {
    hash = (hash * 31 + char.charCodeAt(0)) % 360;
  }
  return hash;
}

/** A positive safe integer in plain digits, else null. Number() alone would accept "1e3", "0x5" and " 5 ". */
export function parseQuoteId(value: string | null): number | null {
  if (value === null || !/^[1-9]\d*$/.test(value)) return null;
  const id = Number(value);
  return Number.isSafeInteger(id) ? id : null;
}

/**
 * The same name on a list card and on that quote's detail page makes the browser morph one into the other.
 * It must be unique on a page, or the browser skips the transition.
 */
export function quoteTransitionName(id: number): string {
  return `quote-${id}`;
}

/** Turns a failed request into a message for the user. `what` names the thing being loaded. */
export function describeError(
  error: unknown,
  what: string,
): { message: string; notFound: boolean; unavailable: boolean } {
  const fail = (message: string, notFound = false) => ({
    message,
    notFound,
    unavailable: error instanceof AppError && error.kind === 'unavailable',
  });

  if (error instanceof UnexpectedResponseShapeError) {
    return fail(`The API answered, but in a format this app can't read: ${error.message}`);
  }
  if (!(error instanceof AppError)) {
    return fail(`Something went wrong while loading ${what}.`);
  }
  if (error.kind === 'notFound') {
    return fail(`${capitalise(what)} was not found. It may have been deleted since the list loaded.`, true);
  }
  return fail(error.userMessage);
}

function capitalise(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1);
}
