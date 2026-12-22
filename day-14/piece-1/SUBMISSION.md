# Day 14 · Piece 1: Reactive forms + accessibility (submission)

A **create-a-quote** form in Angular 21 (Reactive Forms, standalone, zoneless, signals) against my real Week-1 Quotes API (`day-5/piece-6/QuotesApi`, `POST http://localhost:5235/api/quotes`). It extends the Day 13 piece-2 dashboard, copied into `day-14/piece-1/quotes-dashboard`.

---

## (1) My brief to the agent

**Real endpoint, fields and constraints (read from the backend source, not guessed):**

| What | Value | Source |
|---|---|---|
| Endpoint | `POST /api/quotes` | `Extensions/QuoteEndpointExtensions.cs` (`MapPost("")`, name `CreateQuote`) |
| Body | `{ "author": string, "text": string }`, nothing else | `Contracts/CreateQuoteRequest.cs`: `record CreateQuoteRequest(string? Author, string? Text)` |
| `author` | **trimmed**, then required, **≤ 200** chars | `Domain/Quote.cs`: `AuthorMaxLength = 200`, `Quote.Create` |
| `text` | **trimmed**, then required, **≤ 1000** chars | `Domain/Quote.cs`: `TextMaxLength = 1000` |
| Minimum length | none (only "not blank after trim") | `Quote.Create` |
| Success | **201 Created**, `Location: /api/quotes/{id}`, body `{ id, author, text }` | `Results.Created(..., new QuoteResponse(...))` |
| 400 | ValidationProblem `{ errors: { author?: [..], text?: [..], owner?: [..] } }` | `Results.ValidationProblem(result.Errors.GroupBy(e => e.Field)…)` |
| 401 / 403 | **needs a bearer token with `quotes.write`** (`Policies.CanEditQuotes`); 403 problem+json "Quotes can only be created on behalf of a user." for app-only tokens | `.RequireAuthorization(Policies.CanEditQuotes)`, `Program.cs` |
| 500 | problem+json "An unexpected error occurred." | `Middleware/ExceptionMiddleware.cs` |

<details>
<summary><strong>Brief, verbatim</strong> (click to expand)</summary>

````markdown
# Day 14 — Reactive Forms + Accessibility (Angular 21)

## Project Context

I already have an Angular 21 Quotes Dashboard implemented as part of Day 13.

The existing application includes:
- Standalone Angular components (no NgModules).
- Angular Signals for state management.
- `inject()` for dependency injection.
- Typed Quote models (no `any`).
- Existing QuoteService.
- Quotes List and Detail functionality.
- Integration with my real ASP.NET Core Week-1 Quotes API.
- Existing Vitest tests.

Your task is to EXTEND this existing project by implementing a Create Quote form.

Do not recreate the project or unnecessarily modify existing functionality.

---

## 1. Existing Backend API

My real Week-1 API runs at:

`http://localhost:5235`

### Create Quote Endpoint

`POST /api/quotes`

Full endpoint:

`http://localhost:5235/api/quotes`

Actual request body:

```json
{
  "author": "Marcus Aurelius",
  "text": "You have power over your mind."
}
```

Actual fields:
- `author`
- `text`

IMPORTANT:
Before implementing the form, inspect the existing API contract and backend source code if available.

Identify:
- Required fields.
- Maximum and minimum length constraints.
- Backend validation rules.
- Actual response structure.
- HTTP status codes and error response format.

Do not invent fields or validation constraints.

If backend source code is unavailable, clearly identify which constraints still need verification.

Use the existing Angular proxy configuration and QuoteService.

---

## 2. Reactive Forms Implementation

Create a new standalone component:

`CreateQuoteComponent`

Use Angular Reactive Forms.

Requirements:
- FormGroup
- FormControl
- FormBuilder
- Validators
- Strong TypeScript typing
- No `any`.

Create these fields:

1. Author
2. Quote Text

Implement validation matching the actual backend API constraints.

---

## 3. Validation and Error Messages

Display meaningful validation messages.

Examples:
- Author is required.
- Author exceeds the allowed maximum length.
- Quote text is required.
- Quote text exceeds the allowed maximum length.

Show field-level errors at appropriate times, such as after a field has been touched or after submission.

Do not display unnecessary errors before the user interacts with the form.

---

## 4. Accessibility Requirements (a11y)

Implement proper accessibility.

Every input must have:
- An associated HTML label.
- A unique ID.
- Correct aria-invalid binding.
- Correct aria-describedby association when an error exists.

Additional requirements:
- Keyboard-operable form.
- Visible keyboard focus indicators.
- Logical tab order.
- Accessible submit button.
- Appropriate error announcements using aria-live where useful.
- Move focus to the first invalid field after unsuccessful validation.
- Associate server-level errors with an accessible error region.

Ensure aria-describedby references actually existing elements when applicable.

---

## 5. API Integration

Use the existing QuoteService.

If necessary, add:

`createQuote(quote: CreateQuoteRequest)`

Use:

`POST /api/quotes`

Requirements:
- Send only the actual API request fields.
- Use typed request and response models.
- Prevent duplicate submissions.
- Disable the submit button while submitting.
- Show an appropriate loading state.
- Handle successful responses.
- Handle HTTP errors.
- Display useful server-error messages.
- Reset the form after successful creation.

After successful creation, refresh the existing quotes list using the existing architecture.

Avoid unnecessary duplicate API calls.

---

## 6. Required Form States

Test and implement these states:

### A. Empty State
Both fields are empty.

### B. Invalid State
Required fields or length constraints are violated.

### C. Submitting State
The API request is in progress.

### D. Success State
Quote is successfully created.

### E. Server Error State
The API returns an error or becomes unavailable.

The UI should handle each state gracefully.

---

## 7. Architecture and Code Quality

Follow the existing project structure.

Requirements:
- Standalone component.
- Angular 21 conventions.
- Reactive Forms.
- Existing signals-based architecture where appropriate.
- Existing service reuse.
- Strict TypeScript typing.
- No unnecessary dependencies.
- No unrelated refactoring.
- Maintain the existing Day 13 functionality.

Keep component TypeScript, HTML and CSS properly separated.

---

## 8. Testing Requirements

Write or update Vitest tests.

Cover:
1. Component creation.
2. Initial empty form.
3. Required field validation.
4. Maximum/minimum length validation where applicable.
5. Invalid submission.
6. Valid submission.
7. API success response.
8. API server error.
9. Duplicate submission prevention.
10. Loading state.
11. Form reset after success.
12. Focus movement to the first invalid field.

Run the existing test suite and ensure Day 13 tests continue passing.

Run:

`ng test`

`ng build`

Use the actual commands supported by the existing project configuration.

---

## 9. Accessibility Verification

Verify:
- Keyboard-only navigation.
- Labels associated with their controls.
- aria-invalid correctly reflects validation.
- aria-describedby points to the correct error message.
- Focus moves to the first invalid field.
- Error messages are announced appropriately.

Use axe accessibility testing if available.

Do not claim accessibility compliance without performing the checks.

---

## 10. Final Deliverables

After implementation, provide:

1. Files created.
2. Files modified.
3. Complete component TypeScript.
4. Complete component HTML.
5. Component CSS.
6. QuoteService changes.
7. Request/response model changes.
8. Tests written.
9. Build and test results.
10. Actual backend constraints discovered.
11. Explanation of how the form works.
12. Any assumptions or unverified constraints.

---

## 11. Important Instructions

Work like a senior Angular developer reviewing an existing application.

First inspect the existing project and understand its architecture.

Then implement the feature.

Do not:
- Recreate the Angular project.
- Replace existing Day 13 functionality.
- Invent API fields.
- Guess backend validation limits.
- Use `any`.
- Ignore accessibility.
- Claim tests passed without running them.

After implementation, summarize the changes and highlight any decisions that require my review.

I will personally review your code and verify the application against the running Week-1 API.
````

</details>

---

## (2) The agent's output (form component + template)

Exact current files, after the fix in the verification log. Path prefix: `day-14/piece-1/quotes-dashboard/src/app/`.

### `create-quote/create-quote.component.ts`: typed FormGroup, trim-aware validators, submit state signal, focus management, error mapping

```ts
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
```

### `create-quote/create-quote.component.html`: labels, aria-invalid / aria-describedby, live regions

```html
<section class="panel create-panel" [attr.aria-labelledby]="ids.heading">
  <div class="panel__head">
    <h2 [id]="ids.heading">Add a quote</h2>
    <span class="endpoint"><code>POST /api/quotes</code></span>
  </div>

  <!-- Angular adds novalidate: the browser's own bubbles stay out, our messages speak instead. -->
  <!-- No aria-busy here: the status/alert regions live inside this form, and screen readers
       hold back live-region updates inside a busy subtree, so "Saving…" would never be read. -->
  <form class="create-form" [formGroup]="form" (ngSubmit)="submit()">
    <p class="create-form__intro">Both fields are required.</p>

    <!-- ---------- author ---------- -->
    <div class="field" [class.field--invalid]="errorFor('author')">
      <label class="field__label" [for]="ids.field('author')">Author</label>
      <input
        #authorInput
        type="text"
        formControlName="author"
        autocomplete="off"
        aria-required="true"
        [id]="ids.field('author')"
        [readonly]="submitting()"
        [attr.aria-invalid]="errorFor('author') ? 'true' : 'false'"
        [attr.aria-describedby]="describedBy('author')"
      />
      <p class="field__hint" [id]="ids.hint('author')">
        Up to {{ maxLength.author }} characters.
        <span class="field__count" [class.field__count--over]="length('author') > maxLength.author">
          {{ length('author') }} of {{ maxLength.author }} used.
        </span>
      </p>
      @if (errorFor('author'); as message) {
        <p class="field__error" [id]="ids.error('author')">
          <span aria-hidden="true">⚠</span> {{ message }}
        </p>
      }
    </div>

    <!-- ---------- text ---------- -->
    <div class="field" [class.field--invalid]="errorFor('text')">
      <label class="field__label" [for]="ids.field('text')">Quote text</label>
      <textarea
        #textInput
        rows="4"
        formControlName="text"
        aria-required="true"
        [id]="ids.field('text')"
        [readonly]="submitting()"
        [attr.aria-invalid]="errorFor('text') ? 'true' : 'false'"
        [attr.aria-describedby]="describedBy('text')"
      ></textarea>
      <p class="field__hint" [id]="ids.hint('text')">
        Up to {{ maxLength.text }} characters.
        <span class="field__count" [class.field__count--over]="length('text') > maxLength.text">
          {{ length('text') }} of {{ maxLength.text }} used.
        </span>
      </p>
      @if (errorFor('text'); as message) {
        <p class="field__error" [id]="ids.error('text')">
          <span aria-hidden="true">⚠</span> {{ message }}
        </p>
      }
    </div>

    <!-- Server/request errors. Always in the DOM so a new message is announced (role=alert). -->
    <div class="create-alert" role="alert" [id]="ids.serverError">
      @if (serverError(); as message) {
        <div class="create-alert__box">
          <strong>Couldn’t save the quote.</strong>
          <span>{{ message }}</span>
        </div>
      }
    </div>

    <div class="create-form__actions">
      <!-- aria-disabled, not disabled: a disabled button drops keyboard focus to <body> mid-submit.
           submit() ignores presses while a request is in flight. -->
      <button
        type="submit"
        class="btn"
        [class.btn--busy]="submitting()"
        [attr.aria-disabled]="submitting() ? 'true' : null"
        [attr.aria-describedby]="serverError() ? ids.serverError : null"
      >
        @if (submitting()) {
          <svg class="btn__icon btn__icon--spin" viewBox="0 0 24 24" aria-hidden="true">
            <path d="M20 12a8 8 0 1 1-2.34-5.66" />
          </svg>
          Saving…
        } @else {
          Add quote
        }
      </button>

      <!-- Progress and success. Polite: it waits for the screen reader to finish speaking. -->
      <p class="create-status" role="status">
        @if (submitting()) {
          Saving your quote…
        } @else if (createdQuote(); as quote) {
          <span class="create-status__ok">Quote #{{ quote.id }} by {{ quote.author }} was added.</span>
        }
      </p>
    </div>
  </form>
</section>
```

### `create-quote/create-quote.component.css`: visible focus, error not by colour alone

```css
/* Colours come from the parent's custom properties (--ink, --muted, --brand...); fallbacks for standalone use. */
:host {
  display: block;
  --error: #b42318;
  --error-bg: #fef3f2;
  --ok: #067647;
}

.panel {
  padding: 1.25rem;
  border-radius: 18px;
  background: var(--surface, #fff);
  box-shadow: 0 10px 30px rgb(30 27 75 / 10%);
}

.panel__head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  flex-wrap: wrap;
  margin-bottom: 0.75rem;
}

.panel__head h2 {
  margin: 0;
  font-size: 1.15rem;
}

.endpoint code {
  font-size: 0.8rem;
  color: var(--brand-dark, #3730a3);
  background: #eef2ff;
  padding: 0.2rem 0.5rem;
  border-radius: 6px;
}

.create-form__intro {
  margin: 0 0 1rem;
  color: var(--muted, #5f6b7d);
  font-size: 0.9rem;
}

/* ---------- Fields ---------- */
.field {
  margin-bottom: 1.1rem;
}

.field__label {
  display: block;
  font-weight: 600;
  margin-bottom: 0.35rem;
}

.field input,
.field textarea {
  display: block;
  width: 100%;
  font: inherit;
  color: var(--ink, #1d2433);
  padding: 0.6rem 0.75rem;
  border: 1.5px solid #c3cad6;
  border-radius: 10px;
  background: #fff;
}

.field textarea {
  resize: vertical;
  min-height: 6rem;
}

.field input[readonly],
.field textarea[readonly] {
  background: #f5f6fb;
}

/* Error is shown by border AND icon + text, never by colour alone. */
.field--invalid input,
.field--invalid textarea {
  border-color: var(--error);
  border-width: 2px;
}

.field__hint {
  display: flex;
  justify-content: space-between;
  gap: 1rem;
  margin: 0.3rem 0 0;
  font-size: 0.85rem;
  color: var(--muted, #5f6b7d);
}

.field__count--over {
  color: var(--error);
  font-weight: 700;
}

.field__error {
  margin: 0.35rem 0 0;
  font-size: 0.9rem;
  font-weight: 600;
  color: var(--error);
}

/* ---------- Server error / status ---------- */
.create-alert__box {
  display: grid;
  gap: 0.2rem;
  margin-bottom: 1rem;
  padding: 0.75rem 0.9rem;
  border-left: 4px solid var(--error);
  border-radius: 8px;
  background: var(--error-bg);
  color: #7a271a;
}

.create-form__actions {
  display: flex;
  align-items: center;
  gap: 1rem;
  flex-wrap: wrap;
}

.create-status {
  margin: 0;
  font-size: 0.9rem;
  color: var(--muted, #5f6b7d);
}

.create-status__ok {
  color: var(--ok);
  font-weight: 600;
}

/* ---------- Button (mirrors the dashboard's .btn) ---------- */
.btn {
  display: inline-flex;
  align-items: center;
  gap: 0.45rem;
  font: inherit;
  font-weight: 600;
  padding: 0.6rem 1.1rem;
  border: 0;
  border-radius: 10px;
  background: var(--brand, #4f46e5);
  color: #fff;
  cursor: pointer;
}

.btn:hover:not([aria-disabled='true']) {
  background: var(--brand-dark, #3730a3);
}

.btn[aria-disabled='true'] {
  opacity: 0.65;
  cursor: progress;
}

.btn__icon {
  width: 1.1rem;
  height: 1.1rem;
  fill: none;
  stroke: currentColor;
  stroke-width: 2.4;
  stroke-linecap: round;
}

.btn__icon--spin {
  animation: spin 0.9s linear infinite;
}

/* ---------- Focus: visible on every interactive element ---------- */
.btn:focus-visible,
.field input:focus-visible,
.field textarea:focus-visible {
  outline: 3px solid #6366f1;
  outline-offset: 2px;
}

.field--invalid input:focus-visible,
.field--invalid textarea:focus-visible {
  outline-color: var(--error);
}

@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}

@media (prefers-reduced-motion: reduce) {
  .btn__icon--spin {
    animation: none;
  }
}
```

### `services/quote.service.ts`: added `createQuote()`

```ts
  /**
   * POST /api/quotes. Sends exactly { author, text }; answers 201 with the QuoteResponse.
   * Needs a bearer token with the quotes.write scope (see proxy.auto.mjs, QUOTES_API_TOKEN).
   */
  createQuote(request: CreateQuoteRequest): Observable<Quote> {
    const body: CreateQuoteRequest = { author: request.author, text: request.text };
    return this.http
      .post<unknown>(QUOTES_API_URL, body)
      .pipe(map((response) => toQuote(response, 'the created quote')));
  }
```

### `models/quote.model.ts`: added `CreateQuoteRequest` + limits

```ts
/**
 * POST /api/quotes body: record CreateQuoteRequest(string? Author, string? Text).
 * Only these two fields. The owner comes from the caller's token, never from the body.
 */
export interface CreateQuoteRequest {
  author: string;
  text: string;
}

/**
 * Limits from Domain/Quote.cs (Quote.Create). The API TRIMS both values first, then checks:
 *   author: required, at most 200 characters
 *   text:   required, at most 1000 characters
 * There is no minimum length beyond "not blank after trimming".
 */
export const AUTHOR_MAX_LENGTH = 200;
export const TEXT_MAX_LENGTH = 1000;
```

### `quotes/quotes.component.ts`: added `onQuoteCreated()`

```ts
  /**
   * The 201 body is the full QuoteResponse, so the detail pane shows it without another GET.
   * The list is ordered by id, so a new quote lands on the LAST page: with the paged API
   * we know which page that is (totalCount + 1). The list API (day-11/12) has no total:
   * reload the current page. Either way, exactly one list request.
   */
  onQuoteCreated(quote: Quote): void {
    this.detailRequest?.unsubscribe();
    this.selectedId.set(quote.id);
    this.detail.set({ status: 'loaded', data: quote });

    const data = this.listPage();
    if (data?.source === 'paged' && data.totalCount !== null) {
      this.loadPage(Math.max(1, Math.ceil((data.totalCount + 1) / PAGE_SIZE)));
    } else {
      this.refresh();
    }
  }
```

---

## (3) Verification log

**Result:** `ng test` passes **39/39**: 19 new form tests, 2 new dashboard tests, and the 18 Day 13 tests unchanged. `ng build` succeeds with no warnings (245 kB initial, 67 kB transfer). There is no `any` in `src/app`.

**How a11y was checked so far:**
- **axe-core 4.14** runs inside the Vitest suite against the rendered form, empty and after an invalid submit. It found 0 violations. `color-contrast` is off in jsdom because there is no layout, so contrast is still to check in the browser.
- **DOM assertions** check that every `<label for>` matches an input id, that every id in `aria-describedby` resolves to an element, that ids are unique (including across two instances of the form), that `aria-invalid` flips, and that `document.activeElement` lands on the first invalid field.
- **Keyboard and screen reader:** still to do live. See the checklist below.

### States I exercised

| State | How | What happens |
|---|---|---|
| **Empty** | Test | Form invalid but silent: no error text, `aria-invalid="false"`, no request |
| **Invalid: required** | Test: blur an empty field; also `"    "` | "Author is required." / "Quote text is required."; `aria-invalid="true"`; `aria-describedby="…-hint …-error"`, and both ids exist |
| **Invalid: length** | Test: 200/201 (author), 1000/1001 (text), 200 chars plus surrounding spaces | 200 and 1000 pass; 201 and 1001 show "must be 200 characters or fewer (it has 201)"; padded 200 passes, as on the API (it trims) |
| **Invalid submit** | Test: submit empty; submit with only author | No POST; all errors shown; focus goes to **author**, or to **text** when only text is wrong |
| **Submitting** | Test | Button `aria-disabled="true"` and "Saving…", **focus stays on the button**, inputs read-only, `role="status"` says "Saving your quote…" |
| **Duplicate** | Test: click ×2 + `submit()` while in flight | Exactly **one** POST |
| **Success** | Test: flush 201 `{ id: 9, … }` | Body sent is exactly `{ author, text }` (trimmed); status "Quote #9 by Marcus Aurelius was added."; form reset with no stray "required" errors; `created` emitted |
| Success → dashboard | Test | Detail shows #9 **without** a GET; the list loads the page the new quote lands on (`ceil((total+1)/5)`): one request |
| **Server error 500** | Test: problem+json 500 | `role="alert"`: "Couldn't save the quote. The Quotes API returned 500…"; values kept; submit button `aria-describedby` → the alert; retry works and clears it |
| API down | Test: proxy 500 text/plain | "The Quotes API is not responding." |
| **401** (no token) | Test | "Not signed in (401)… quotes.write scope. Your quote was not saved." |
| 403 | Test: real problem title | Shows "Quotes can only be created on behalf of a user" |
| **400 from the API** | Test: `errors.text` + `errors.owner` | The text message lands **on the text field** (aria-invalid, describedby), focus moves there; "owner" goes to the alert; editing the field clears the server error |

### Still to verify live (against :5235, in a real browser)

- [ ] Keyboard only: Tab goes Refresh → search → rows → pager → Quote # → Open → **Author → Quote text → Add quote**. The focus ring is visible on each field and the button. Enter on Add quote submits.
- [ ] Screen reader (NVDA + Chrome): focusing Author reads "Author, edit, required, Up to 200 characters, 0 of 200 used". After an empty submit it reads "invalid entry… Author is required." "Saving your quote…" and "Quote #N … was added" are read without moving focus.
- [ ] axe DevTools on the page: contrast of the hint, error and status text.
- [ ] Live 401: `npm start` **without** a token, submit a valid quote, and the alert shows the 401 message.
- [x] Live 201: started with `QUOTES_API_TOKEN`, added #13 (Om) and #14 (Sai). "Quote #14 by Sai was added.", the form was reset, #14 was highlighted on page 2 of 2 and "9 total" was shown.

### The bug I caught and made the agent fix

**`aria-busy` on the form silenced the "submitting" announcement (an aria wiring that reads nothing).**
The first version put `[attr.aria-busy]="submitting()"` on the `<form>`. The `role="status"` region that says "Saving your quote…" is **inside** that form. Screen readers (NVDA, JAWS) hold back live-region updates inside an `aria-busy="true"` subtree until busy clears, so the submitting state was never spoken. The success message arrives after busy clears, so it masked the problem. The agent's test checked only that the attribute was there (`toBe('true')`), so it passed and proved the wrong thing.
**Fix:** `aria-busy` is removed. The busy state is carried by the status text, `aria-disabled` on the button and read-only fields. The test now asserts that neither live region has an `aria-busy="true"` ancestor.

**Other wrong guesses I checked for, which the agent got right because the brief made it read the backend:**
- `Validators.required` / `Validators.maxLength` would **not** match the API, which trims first. `"   "` would pass the client and get a 400, and a 200-character author with a trailing space would be rejected by the client but accepted by the API. Custom `trimmedRequired` / `trimmedMaxLength` validators match `Quote.Create`.
- No invented fields. No `minLength` (the API has none). The `owner` comes from the token, not the body.
- Auth: the brief never said POST needs a token. The agent found `.RequireAuthorization(Policies.CanEditQuotes)` and mapped 401/403 to their own messages instead of "server error".

### Found in the live run (screenshots), fixed after

The tests passed, but running against :5235 in Chrome showed two problems that jsdom can't:

1. **The Detail card can overlap the top-right of the form when scrolling.** `.detail-panel` is `position: sticky` (from Day 13) and the form is a full-width row below it. I tried moving the form into the left column, but **kept the original full-width layout by choice** and reverted that change. Known, cosmetic, not fixed.
2. **The detail said "Fetched from GET /api/quotes/14" for a quote that was never fetched.** It was the POST's 201 body; the label was hard-coded. **Fix:** a `detailFromCreate` signal. The label now reads "Just created: returned by POST /api/quotes (201)", and goes back to "Fetched from GET…" when a row is selected. The test asserts both.

Live, the empty submit showed both required errors with red borders and no request, as expected. No focus ring showed on Author after a **mouse** click on Add quote. That is correct: `:focus-visible` shows the ring only after keyboard use, so this needs checking with Enter from the keyboard.

### Screenshots (live against the Week-1 API on :5235)

**1. Filled form, before submit.** The counters count trimmed characters (3 of 200, 36 of 1000).

![Filled form before submit](<quotes-dashboard/src/app/Images/piece1-1-filled.png>)

**2. Success.** "Quote #14 by Sai was added." The form is reset, #14 shows in the detail and is highlighted on page 2 of 2 (the page the new quote lands on). This was taken before the label fix: the detail still says "Fetched from GET /api/quotes/14"; it now says "Just created: returned by POST /api/quotes (201)".

![Success: quote #14 added](<quotes-dashboard/src/app/Images/piece1-2-success.png>)

**3. List after creating.** "9 total". The new quotes #12 and #13 are on page 2, and #13 is open in the detail.

![List after creating quotes](<quotes-dashboard/src/app/Images/piece1-3-list-after-create.png>)

**4. Invalid state.** Pressing Add quote with both fields empty shows "Author is required." and "Quote text is required." with red borders, and sends no request.

![Invalid submit: both required errors shown](<quotes-dashboard/src/app/Images/piece1-4-invalid-submit.png>)

### What breaks if my quote contract changes

| Contract change | What breaks / what the app does |
|---|---|
| A field is renamed in the **request** (`text` → `content`) | Every POST gets a **400** keyed `content`. That isn't a form field, so the message shows in the alert ("The API rejected the quote: Content is required."), not on the Quote text field. The form can't succeed until `CreateQuoteRequest` changes. The compiler then flags the template, `FIELD_LABELS`, `MAX_LENGTHS` and `FIELD_ORDER`, because they are typed by `keyof CreateQuoteRequest` |
| A field is renamed in the **response** (`text` → `content`) | The 201 succeeds but `toQuote()` throws: "The API answered, but not with the quote this app expected… The quote may have been saved." No fake success, no blank card |
| A **new required field** (e.g. `source`) | Every POST gets a 400. The `errors.source` key is not a form field, so it shows in the alert: "The API rejected the quote: Source is required." The form needs a new control, label, hint and error to fix it |
| A **tightened length** (e.g. author 200 → 100) | The client allows 101–200, the API returns 400 "Author cannot exceed 100 characters.", and that message lands on the Author field with focus. It works, but the hint and counter lie until `AUTHOR_MAX_LENGTH` in `quote.model.ts` changes |
| A **loosened length** | The client blocks valid input. Nothing tells you: only reading `Quote.cs` catches it |
| A **min length** added | Same as tightened: the server 400 shows on the field; a client validator is needed for early feedback |
| Scope renamed (`quotes.write`) or token lifetime | 403/401 with an explanatory message; only the token changes |
| Port changes | Only the proxy config changes |
