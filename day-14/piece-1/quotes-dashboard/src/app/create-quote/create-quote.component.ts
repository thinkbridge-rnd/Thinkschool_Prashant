import { HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
} from '@angular/forms';
import { Subscription } from 'rxjs';

import { AUTHOR_MAX_LENGTH, CreateQuoteRequest, Quote, TEXT_MAX_LENGTH } from '../models/quote.model';
import { QuoteService, UnexpectedResponseShapeError } from '../services/quote.service';

/** The two fields of POST /api/quotes, and nothing else. */
export type QuoteField = keyof CreateQuoteRequest;

type CreateQuoteForm = FormGroup<{ [K in QuoteField]: FormControl<string> }>;

/** One signal value for the request, so "submitting" can never sit next to an old error or success. */
export type SubmitState =
  | { status: 'idle' }
  | { status: 'submitting' }
  | { status: 'success'; quote: Quote }
  | { status: 'error'; message: string };

const FIELD_LABELS: Record<QuoteField, string> = { author: 'Author', text: 'Quote text' };
const MAX_LENGTHS: Record<QuoteField, number> = { author: AUTHOR_MAX_LENGTH, text: TEXT_MAX_LENGTH };
/** Focus order for "first invalid field": the same as the DOM / tab order. */
const FIELD_ORDER: readonly QuoteField[] = ['author', 'text'];

let nextInstanceId = 0;

/**
 * The API trims before validating (Quote.Create), so "   " is missing and leading/trailing
 * spaces don't count towards the limit. Validators.required / maxLength would get both wrong.
 */
export const trimmedRequired: ValidatorFn = (control: AbstractControl): ValidationErrors | null =>
  typeof control.value === 'string' && control.value.trim().length > 0 ? null : { required: true };

export function trimmedMaxLength(max: number): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const length = typeof control.value === 'string' ? control.value.trim().length : 0;
    return length > max ? { maxlength: { requiredLength: max, actualLength: length } } : null;
  };
}

@Component({
  selector: 'app-create-quote',
  imports: [ReactiveFormsModule],
  templateUrl: './create-quote.component.html',
  styleUrl: './create-quote.component.css',
})
export class CreateQuoteComponent {
  private readonly quoteService = inject(QuoteService);
  private readonly injector = inject(Injector);
  private readonly authorInput = viewChild.required<ElementRef<HTMLInputElement>>('authorInput');
  private readonly textInput = viewChild.required<ElementRef<HTMLTextAreaElement>>('textInput');
  private request?: Subscription;

  /** Emits the QuoteResponse from the 201, so the parent can refresh its list. */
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

  readonly form: CreateQuoteForm = inject(FormBuilder).nonNullable.group({
    author: ['', [trimmedRequired, trimmedMaxLength(AUTHOR_MAX_LENGTH)]],
    text: ['', [trimmedRequired, trimmedMaxLength(TEXT_MAX_LENGTH)]],
  });

  readonly state = signal<SubmitState>({ status: 'idle' });
  /** Set by a submit attempt: from then on every invalid field shows its error, touched or not. */
  readonly submitted = signal(false);

  readonly submitting = computed(() => this.state().status === 'submitting');
  readonly serverError = computed(() => {
    const state = this.state();
    return state.status === 'error' ? state.message : '';
  });
  readonly createdQuote = computed(() => {
    const state = this.state();
    return state.status === 'success' ? state.quote : null;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.request?.unsubscribe());
  }

  submit(): void {
    // The button stays focusable while submitting (aria-disabled), so guard here:
    // Enter twice, or a double click, must not POST twice.
    if (this.submitting()) {
      return;
    }

    this.submitted.set(true);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.state.set({ status: 'idle' });
      this.focusFirstInvalid();
      return;
    }

    const { author, text } = this.form.getRawValue();
    const request: CreateQuoteRequest = { author: author.trim(), text: text.trim() };

    this.state.set({ status: 'submitting' });
    this.request = this.quoteService.createQuote(request).subscribe({
      next: (quote) => {
        this.form.reset();
        this.submitted.set(false);
        this.state.set({ status: 'success', quote });
        this.created.emit(quote);
      },
      error: (error: unknown) => {
        const failure = describeCreateError(error);
        // 400 errors for author/text go onto the fields themselves, next to their input.
        for (const field of FIELD_ORDER) {
          const message = failure.fieldErrors[field];
          if (message) {
            const control = this.form.controls[field];
            control.setErrors({ ...control.errors, server: message });
            control.markAsTouched();
          }
        }
        this.state.set({ status: 'error', message: failure.message });
        if (this.form.invalid) {
          this.focusFirstInvalid();
        }
      },
    });
  }

  /** Error text for a field, or null while it should stay quiet (untouched and no submit yet). */
  errorFor(name: QuoteField): string | null {
    const control = this.form.controls[name];
    if (control.valid || !(control.touched || this.submitted())) {
      return null;
    }
    const errors = control.errors ?? {};
    const label = FIELD_LABELS[name];
    if (errors['required']) {
      return `${label} is required.`;
    }
    if (errors['maxlength']) {
      const { requiredLength, actualLength } = errors['maxlength'] as { requiredLength: number; actualLength: number };
      return `${label} must be ${requiredLength} characters or fewer (it has ${actualLength}).`;
    }
    if (typeof errors['server'] === 'string') {
      return errors['server'];
    }
    return `${label} is not valid.`;
  }

  /** The hint is always referenced; the error only while it is on screen, so every id resolves. */
  describedBy(name: QuoteField): string {
    return this.errorFor(name) ? `${this.ids.hint(name)} ${this.ids.error(name)}` : this.ids.hint(name);
  }

  /** Characters the API will count: after trimming. */
  length(name: QuoteField): number {
    return this.form.controls[name].value.trim().length;
  }

  private focusFirstInvalid(): void {
    const first = FIELD_ORDER.find((name) => this.form.controls[name].invalid);
    if (!first) {
      return;
    }
    const element = first === 'author' ? this.authorInput() : this.textInput();
    // After the next render, so aria-invalid and aria-describedby are already set when the
    // screen reader announces the newly focused field.
    afterNextRender(() => element.nativeElement.focus(), { injector: this.injector });
  }
}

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
