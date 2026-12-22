# Day 14 · Piece 2: Signal Forms preview (submission)

The same **create-a-quote** form as piece-1, rebuilt on the **Signal Forms preview API** (`@angular/forms/signals`, Angular **21.2.28**), against my real Week-1 endpoint **`POST http://localhost:5235/api/quotes`** with body **`{ author, text }`** (`day-5/piece-6/QuotesApi`).

---

## (1) My brief to the agent

````markdown
# Day 14 · Piece 2: rebuild the create-quote form with Signal Forms (preview)

Work in day-14/piece-2/quotes-dashboard: a copy of piece-1 (Angular 21.2, standalone, zoneless,
signals, Vitest). Rebuild ONLY CreateQuoteComponent with the Signal Forms preview API
(@angular/forms/signals). Dashboard, service, model, proxy and CSS stay as they are.

## Real endpoint and fields (unchanged from piece-1, from the backend source)
POST http://localhost:5235/api/quotes   (proxied as /api/quotes)
Body: { "author": string, "text": string }, nothing else. The owner comes from the token.
Domain/Quote.cs, Quote.Create(): both values are TRIMMED, then
  author: required, max 200   text: required, max 1000   (no minimum)
201 -> { id, author, text }. 400 ValidationProblem { errors: { author|text|owner: [..] } }.
401/403 without a quotes.write token. 500 problem+json.

## Build
- The model is a signal of the request body; form(model, schema, { submission }).
- [formRoot] on the <form>, [formField] on each control. No ReactiveFormsModule.
- Validators must match the API (it trims). Don't assume the built-in required()/maxLength()
  behave like the backend: check the installed version's source and prove it.
- submit(): POST via the existing QuoteService.createQuote(); put 400 author/text errors on
  their fields; other failures in the alert region. Retry must work after a 500.
- Keep piece-1's template, ids, aria-invalid / aria-describedby, live regions and
  focus-to-first-invalid exactly. Same behaviour, so piece-1's tests should pass unchanged
  except where they touch the Reactive Forms API.
- No `any`. Check the API against the installed @angular/forms d.ts (it's a preview:
  names change between 21.x releases). Don't guess.

## Verify
States: pristine / dirty / touched, validators firing (incl. "   " and 200 + spaces),
error display, a clean submit (201) and failed submits (400 field error, 500 + retry,
401). ng test + ng build. Then write a short Signal Forms vs Reactive Forms comparison:
where it's simpler, where it's still rough. Don't claim parity you didn't test.
````

---

## (2) The agent's output (Signal Forms version)

Exact current files. Path prefix: `day-14/piece-2/quotes-dashboard/src/app/create-quote/`.

### `create-quote.component.ts`: Signal Forms: form(), validate() rules, readonly(), submit() action, focusBoundControl()

```ts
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
import { QuoteService } from '../services/quote.service';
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
  private readonly quoteService = inject(QuoteService);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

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
        this.quoteService.createQuote(request).pipe(takeUntilDestroyed(this.destroyRef)),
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
```

### `create-quote.component.html`: [formRoot] + [formField]; a11y wiring unchanged from piece-1

```html
<section class="panel create-panel" [attr.aria-labelledby]="ids.heading">
  <div class="panel__head">
    <h2 [id]="ids.heading">Add a quote</h2>
    <span class="endpoint"><code>POST /api/quotes</code></span>
  </div>

  <!-- [formRoot] adds novalidate and runs submit(quoteForm) on the submit event (Signal Forms). -->
  <!-- No aria-busy here: the status/alert regions live inside this form, and screen readers
       hold back live-region updates inside a busy subtree, so "Saving…" would never be read. -->
  <form class="create-form" [formRoot]="quoteForm">
    <p class="create-form__intro">Both fields are required.</p>

    <!-- ---------- author ---------- -->
    <div class="field" [class.field--invalid]="errorFor('author')">
      <label class="field__label" [for]="ids.field('author')">Author</label>
      <input
        type="text"
        [formField]="quoteForm.author"
        autocomplete="off"
        aria-required="true"
        [id]="ids.field('author')"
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
        rows="4"
        [formField]="quoteForm.text"
        aria-required="true"
        [id]="ids.field('text')"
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


**Template diff vs piece-1 (the only template changes):**

```diff
-  <form class="create-form" [formGroup]="form" (ngSubmit)="submit()">
+  <form class="create-form" [formRoot]="quoteForm">
   ...
-        #authorInput
-        formControlName="author"
+        [formField]="quoteForm.author"
-        [readonly]="submitting()"
   ...
-        #textInput
-        formControlName="text"
+        [formField]="quoteForm.text"
-        [readonly]="submitting()"
```

Labels, ids, `aria-required`, `aria-invalid`, `aria-describedby`, the `role="alert"` and `role="status"` regions and the `aria-disabled` button are unchanged from piece-1.

---

## (3) Verification log

**Result:** `ng test` passes **42/42**: 22 form tests (piece-1's 19, ported, plus 3 Signal Forms state tests), and the 19 dashboard + 1 app tests unchanged. `ng build` is clean (253 kB initial, 69.5 kB transfer; +8 kB vs piece-1 for `@angular/forms/signals`). No `any`.

Most of piece-1's tests ported with only API-level edits: `component.form.getRawValue()` → `component.model()`, `form.controls.x.valid` → `quoteForm.x().valid()`. The DOM assertions (labels, `aria-*`, focus, live regions, request body) did not change and still pass. So **for this form** the behaviour is the same as piece-1. That's a claim about this form, not general parity.

### States and edges I exercised

| State | How | What I saw |
|---|---|---|
| **Pristine** | Test | `dirty() = false`, `touched() = false`, no error text, `aria-invalid="false"`, no request |
| **Dirty, not touched** | Test: `input` event only | `dirty() = true`, `touched() = false`, `invalid() = true`: the validator **fires**, but the error **stays hidden** until touched |
| **Touched** | Test: `blur` | `touched() = true`; "Author is required." appears, `aria-invalid="true"`, `aria-describedby` → hint + error (both ids exist); the other field stays quiet |
| Model binding | Test | Typing writes straight into `model()`: `{ author: 'Seneca', text: '…' }`, the exact request body |
| **Validators** | Test | `"    "` → "Quote text is required."; author 200 ok / 201 error; text 1000 ok / 1001 error; 200 chars + surrounding spaces is **valid** (matches the API) |
| **Failed submit (client)** | Test: empty submit | `submit()` marks all touched, `onInvalid` runs, **no POST**, both errors shown, focus on Author (`focusBoundControl()`); only text wrong → focus on text |
| **Submitting** | Test | Button `aria-disabled="true"` + "Saving…", focus stays on it, both fields get native `readonly` from the `readonly()` rule, `role="status"` = "Saving your quote…" |
| Double submit | Test: 2 clicks + a 3rd submit event while in flight | Exactly **1** POST (`submit()` refuses concurrent submits) |
| **Clean submit (201)** | Test | Body exactly `{ author, text }`, trimmed; status "Quote #9 by Marcus Aurelius was added."; `reset()` sets the model to empty **and** clears dirty/touched, so no stray "required" errors |
| **Failed submit (server 400)** | Test: `errors.text` + `errors.owner` | Text message lands **on the text field** (returned from the action as a field error), focus moves there; "owner" goes to the alert; editing the field **clears the server error automatically** |
| Failed submit (500 / API down / 401 / 403) | Test | Alert region with the right message; values kept; **retry with the same values sends a new POST** |
| No native validation attrs | Test | No `maxlength` / `required` attribute on the inputs; `novalidate` on the form |

**Checked live** (against :5235):
- [x] 401 without a token: the alert shows "Not signed in (401)…" and the values are kept (screenshot 1 below).
- [x] 201 with the token: "Quote #16 by Om was added.", the form is reset, the detail says "returned by POST /api/quotes (201)", and the list is on page 3 of 3 (screenshot 2 below).

- [x] Pristine / dirty / touched: no errors until a field is left; then only that field shows its error (screenshots 3–5).
- [x] Failed client submit: an empty submit shows both required errors, and no request is sent (screenshot 6).

- [x] Validators firing: spaces only → "Quote text is required.", 0 of 1000 (screenshot 7); 201 characters → length error, input not truncated (screenshot 8).

**Not checked live:** keyboard-only path and focus ring. Only the unit tests cover them (focus moves to the first invalid field; the focus ring is CSS `:focus-visible`).

### Screenshots (live against the Week-1 API on :5235)

**1. Failed submit (server, 401).** Without a token the API answers 401: the alert shows the message, and the values are kept for a retry.

![Server error 401](<quotes-dashboard/src/app/Images/piece2-1-server-error-401.png>)

**2. Clean submit (201).** "Quote #16 by Om was added." The form is reset with no stray errors, the detail shows "returned by POST /api/quotes (201)", and the list is on page 3 of 3 with #16 highlighted.

![Clean submit: quote #16 added](<quotes-dashboard/src/app/Images/piece2-2-clean-submit.png>)

**3. Pristine.** After a reload, nothing has been touched yet, so no errors show.

![Pristine](<quotes-dashboard/src/app/Images/piece2-3-pristine.png>)

**4. Dirty, valid.** Typing "Shiv" changes the value, and no error shows while it's valid.

![Dirty, valid](<quotes-dashboard/src/app/Images/piece2-4-dirty-valid.png>)

**5. Touched.** Leaving Author empty and tabbing out shows "Author is required." and a red border. Quote text hasn't been touched, so it stays quiet.

![Touched](<quotes-dashboard/src/app/Images/piece2-5-touched.png>)

**6. Failed submit (client).** Add quote with both fields empty shows both required errors, and no request is sent.

![Empty submit](<quotes-dashboard/src/app/Images/piece2-6-empty-submit.png>)

**7. Validator: spaces only.** Quote text with only spaces counts as **0 of 1000** (trimmed, like the API) and shows "Quote text is required." The built-in `required()` would have accepted it.

![Spaces only](<quotes-dashboard/src/app/Images/piece2-7-spaces-only.png>)

**8. Validator: over 200.** The paste is **not cut off**: "201 of 200 used." in red and "Author must be 200 characters or fewer (it has 201)." No native `maxlength` truncates the input, unlike the built-in `maxLength()`.

![Over 200 characters](<quotes-dashboard/src/app/Images/piece2-8-over-200.png>)

### Wrong assumption I caught and made the agent fix

**"Swap `Validators.required` / `Validators.maxLength` for Signal Forms' `required()` / `maxLength()` and it's the same."** It isn't, for my API. `Quote.Create` trims before checking. I made the agent prove the built-ins' behaviour on 21.2.28 with a throwaway probe (`required(p.author); maxLength(p.author, 200)`):

```
"   "            -> blankValid: true     (required() does NOT fire: isEmpty() is value === '')
200 chars + " "  -> paddedValid: false   (maxLength() counts the raw length)
DOM              -> maxlength="200", required   (written onto the <input> by [formField])
```

So with the built-ins:
- `"   "` passes the client and the API answers **400 "Author is required."**;
- a 200-character author with a trailing space is **blocked** by the client, though the API accepts it;
- the native `maxlength="200"` makes the browser **silently cut off a long paste** at 200 characters (counting spaces), so the user never sees the length error.

**Fix:** custom `validate()` rules (`notBlank`, `trimmedMaxLength`) that trim like `Quote.Create`. A test pins the result: no native `maxlength` / `required`, and 200 + spaces is valid.

**A second trap, checked the same way: root-level submission errors block "Try again".** The Signal Forms way to report a failure is to return errors from the `submit()` action. For a 500 there's no field to blame, so the error lands on the root. A probe showed the form then stays `invalid()` until a value changes, so pressing Add quote again with the same values **never calls the action** (`calls: 1`, `retry: false`). After "API not responding", Try again would silently do nothing. **Fix:** only `author`/`text` 400 errors go back into the form tree. Everything else goes to the component's `serverError` signal and the alert. The test "500 → retry sends a new POST" pins it.

Smaller things found reading the diff: `#authorInput` / `#textInput` were left over from piece-1's `viewChild` focus (dead with `focusBoundControl()`), so I removed them. The template had been rewritten with CRLF line endings, so the diff showed every line changed; I normalised it to LF so the real 6-line change is visible. Ported tests selected inputs by `formcontrolname`, which Signal Forms doesn't render (21 failures until fixed).

### Signal Forms vs Reactive Forms (this form)

**Simpler**
- **The model is the request body.** `signal<CreateQuoteRequest>()` plus `form(model, …)`, with no `FormGroup<{ [K]: FormControl<string> }>` type gymnastics and no `nonNullable` builder. Typing goes straight into `model()`.
- **`submit()` does the plumbing I hand-wrote in piece-1.** It marks all fields touched, runs the action only if valid, calls `onInvalid` otherwise, and refuses concurrent submits. Gone: the `submitted` signal, `markAllAsTouched()`, and the `if (submitting) return` guard.
- **Server errors are first-class.** Return `[{ fieldTree: field.text, kind: 'server', message }]` from the action and they appear on the field. They clear on the next edit by themselves. In piece-1 that was `setErrors()` and relying on the next `updateValueAndValidity()`.
- **Focus:** `quoteForm.text().focusBoundControl()` replaces two `viewChild` `ElementRef`s.
- **Read-only while saving** is a schema rule (`readonly(path.author, () => submitting())`), and the directive writes the attribute.
- **All state is signals** (`dirty()`, `touched()`, `errors()`, `submitting()`), so it fits the zoneless, signal-based dashboard with no `valueChanges` subscriptions.
- **Template type-checking:** `[formField]="quoteForm.text"` is checked against `CreateQuoteRequest`. Piece-1's `formControlName="text"` is just a string.
- Component: **168 lines** vs piece-1's ~190 (292 minus the error mapping, which moved unchanged to `create-quote-errors.ts`). Smaller, not dramatically.

**Still rough**
- **Everything is `@experimental`** (21.0.0; the `submission` options are tagged 21.2.0). The API has changed across 21.x releases, so this code targets the installed 21.2.28 and was checked against its d.ts. Expect edits on upgrade.
- **The built-in validators don't match a trimming backend**, and `maxLength()` writes a native `maxlength` that truncates input (above). Reactive Forms' `Validators.maxLength` does not touch the DOM.
- **Root-level submission errors block retry** until a value changes (above). And an action returning `[]` makes `submit()` resolve `true`, even when I chose not to put a 500 in the form tree. The boolean isn't a reliable success signal here.
- **No a11y help.** `aria-invalid`, `aria-describedby`, error ids, live regions and the "show after touched" rule are still manual, exactly as in piece-1.
- **Testing friction:** `submit()` is a Promise, so tests flush microtasks before asserting. There's no `formcontrolname`-style attribute to select by. The docs and examples for edge cases are thin; I had to read the compiled source (`isEmpty`, `setNativeDomProperty`, `submit`) to know what it really does.

**Verdict for this form:** Signal Forms is less code and a better fit for a signals app, but **not** a drop-in swap. The two default behaviours that look equivalent (`required`, `maxLength`) are wrong for my API. I'd use it for new signal-first forms once it's stable. I'd keep Reactive Forms where the team relies on its stable API.

### What breaks if my Week-1 quote contract changes

| Contract change | What happens in the Signal Forms version |
|---|---|
| Request field renamed (`text` → `content`) in `CreateQuoteRequest` | **Compile errors** in the template (`quoteForm.text` no longer exists), in the schema (`path.text`), and in `FIELD_LABELS` / `MAX_LENGTHS` / `FIELD_ORDER`. Stronger than piece-1, whose `formControlName="text"` string is not type-checked. If only the **API** renames (model not updated): every POST gets a 400 keyed `content`, which isn't a form field, so it shows in the alert |
| Response field renamed (`text` → `content`) | `toQuote()` throws: "The API answered, but not with the quote this app expected… may have been saved." No fake success |
| New required field (e.g. `source`) | 400 "Source is required." in the alert. Fix: add `source` to `CreateQuoteRequest` (the compiler then demands it in `EMPTY` and the model), plus a `validate()` rule and a `[formField]` input |
| Tightened length (author 200 → 100) | Client allows 101–200 → API 400 "Author cannot exceed 100 characters." → shown **on the Author field** with focus (server error in the form tree). Hint and counter are wrong until `AUTHOR_MAX_LENGTH` changes |
| Backend stops trimming | My trimmed validators become too lenient for leading/trailing spaces (then the built-ins would be the right choice) |
| Auth scope / token | 401/403 message in the alert; only the token changes |
