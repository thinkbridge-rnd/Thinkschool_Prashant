import { Component, DestroyRef, Injector, afterNextRender, computed, inject, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  FieldTree,
  FormField,
  FormRoot,
  TreeValidationResult,
  ValidationError,
  form,
  readonly,
  validate,
} from '@angular/forms/signals';
import { EmptyError, firstValueFrom } from 'rxjs';

import { AUTHOR_MAX_LENGTH, CreateQuoteRequest, Quote, TEXT_MAX_LENGTH } from '../models/quote.model';
import { QuotesStore } from '../quotes/quotes.store';
import { FIELD_ORDER, QuoteField, describeCreateError } from './create-quote-errors';

const FIELD_LABELS: Record<QuoteField, string> = { author: 'Author', text: 'Quote text' };
const MAX_LENGTHS: Record<QuoteField, number> = { author: AUTHOR_MAX_LENGTH, text: TEXT_MAX_LENGTH };
const EMPTY: CreateQuoteRequest = { author: '', text: '' };

let nextInstanceId = 0;

/*
 * Why validate() and not the built-in required() / maxLength() from @angular/forms/signals:
 * the API (Domain/Quote.cs, Quote.Create) TRIMS before checking. The built-ins don't:
 *   - required() only rejects '' (isEmpty: value === ''), so "   " passes here and gets a 400 there;
 *   - maxLength() counts the raw length, so 200 chars + a trailing space fails here but passes there;
 *   - maxLength() also makes [formField] write a native maxlength attribute, which silently
 *     truncates a long paste instead of showing an error.
 */
function notBlank(label: string) {
  return ({ value }: { value: () => string }): ValidationError | undefined =>
    value().trim().length === 0 ? { kind: 'required', message: `${label} is required.` } : undefined;
}

function trimmedMaxLength(label: string, max: number) {
  return ({ value }: { value: () => string }): ValidationError | undefined => {
    const length = value().trim().length;
    return length > max
      ? { kind: 'maxLength', message: `${label} must be ${max} characters or fewer (it has ${length}).` }
      : undefined;
  };
}

@Component({
  selector: 'app-create-quote',
  imports: [FormField, FormRoot],
  templateUrl: './create-quote.component.html',
  styleUrl: './create-quote.component.css',
})
export class CreateQuoteComponent {
  private readonly store = inject(QuotesStore);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  /** Emits the QuoteResponse from the 201, so the parent can link to it. The list itself is updated by the store. */
  readonly created = output<Quote>();

  /** Unique per instance, so two forms on one page never share label/aria ids. */
  readonly ids = (() => {
    const prefix = `create-quote-${nextInstanceId++}`;
    return {
      heading: `${prefix}-heading`,
      serverError: `${prefix}-server-error`,
      field: (name: QuoteField) => `${prefix}-${name}`,
      hint: (name: QuoteField) => `${prefix}-${name}-hint`,
      error: (name: QuoteField) => `${prefix}-${name}-error`,
    };
  })();

  readonly maxLength = MAX_LENGTHS;

  /** The model IS the request body: exactly { author, text }, nothing invented. */
  readonly model = signal<CreateQuoteRequest>({ ...EMPTY });

  readonly quoteForm: FieldTree<CreateQuoteRequest> = form(
    this.model,
    (path) => {
      validate(path.author, notBlank(FIELD_LABELS.author));
      validate(path.author, trimmedMaxLength(FIELD_LABELS.author, AUTHOR_MAX_LENGTH));
      validate(path.text, notBlank(FIELD_LABELS.text));
      validate(path.text, trimmedMaxLength(FIELD_LABELS.text, TEXT_MAX_LENGTH));
      // Read-only while the POST is in flight ([formField] writes the native readonly attribute).
      readonly(path.author, () => this.submitting());
      readonly(path.text, () => this.submitting());
    },
    {
      // <form [formRoot]> calls submit() on the submit event. submit() marks every field touched,
      // runs `action` only if the form is valid, and refuses a second call while one is running.
      submission: {
        action: (field) => this.save(field),
        onInvalid: () => this.focusFirstInvalid(),
      },
    },
  );

  readonly submitting = computed(() => this.quoteForm().submitting());
  readonly serverError = signal('');
  readonly createdQuote = signal<Quote | null>(null);

  /** Error text for a field, or null while it should stay quiet (not touched yet). */
  errorFor(name: QuoteField): string | null {
    const field = this.quoteForm[name]();
    if (!field.touched()) {
      return null;
    }
    const [first] = field.errors();
    return first ? (first.message ?? `${FIELD_LABELS[name]} is not valid.`) : null;
  }

  /** The hint is always referenced; the error only while it is on screen, so every id resolves. */
  describedBy(name: QuoteField): string {
    return this.errorFor(name) ? `${this.ids.hint(name)} ${this.ids.error(name)}` : this.ids.hint(name);
  }

  /** Characters the API will count: after trimming. */
  length(name: QuoteField): number {
    return this.model()[name].trim().length;
  }

  /** The submission action. Returning errors puts them on the fields (cleared when the value changes). */
  private async save(field: FieldTree<CreateQuoteRequest>): Promise<TreeValidationResult> {
    this.serverError.set('');
    this.createdQuote.set(null);
    const { author, text } = this.model();
    const request: CreateQuoteRequest = { author: author.trim(), text: text.trim() };

    try {
      const quote = await firstValueFrom(
        this.store.create(request).pipe(takeUntilDestroyed(this.destroyRef)),
      );
      this.quoteForm().reset({ ...EMPTY }); // value back to empty AND touched/dirty cleared
      this.createdQuote.set(quote);
      this.created.emit(quote);
      return undefined;
    } catch (error: unknown) {
      if (error instanceof EmptyError) {
        return undefined; // component destroyed mid-request: nothing to show
      }
      const failure = describeCreateError(error);
      this.serverError.set(failure.message);
      const fieldErrors = FIELD_ORDER.flatMap((name) => {
        const message = failure.fieldErrors[name];
        return message ? [{ fieldTree: field[name], kind: 'server', message }] : [];
      });
      if (fieldErrors.length > 0) {
        this.focusFirstInvalid();
      }
      return fieldErrors;
    }
  }

  private focusFirstInvalid(): void {
    // After the next render, so aria-invalid and aria-describedby are already set when the
    // screen reader announces the newly focused field.
    afterNextRender(
      () => {
        const first = FIELD_ORDER.find((name) => this.errorFor(name) !== null);
        if (first) {
          this.quoteForm[first]().focusBoundControl();
        }
      },
      { injector: this.injector },
    );
  }
}
