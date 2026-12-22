# Day 14 · Piece 2: Signal Forms preview (create a quote)

The **same create-a-quote form** as piece-1, rebuilt with the **Signal Forms preview API** (`@angular/forms/signals`, Angular 21.2.28), against the same real Week-1 endpoint: `POST http://localhost:5235/api/quotes` with `{ author, text }`. Submission write-up, with the Signal Forms vs Reactive Forms comparison: [SUBMISSION.md](SUBMISSION.md).

## What we did so far (Day 14)

| Piece | What | Where |
|---|---|---|
| **Piece 1**: Reactive forms + a11y | Create-quote form with Reactive Forms (`FormBuilder`, typed `FormGroup`), trim-aware validators matching `Domain/Quote.cs`, `aria-invalid` / `aria-describedby`, focus to the first invalid field, live regions, 400/401/403/500 handling, list refresh after a 201. 39 tests incl. axe. Verified live (screenshots) | [../piece-1](../piece-1/README.md) |
| **Piece 2**: Signal Forms preview | Same form, same template and a11y, same behaviour, rebuilt on `form()` / `[formField]` / `[formRoot]` / `submit()`. 42 tests (piece-1's tests ported + Signal Forms state tests) | this folder |

## The real contract (unchanged, `day-5/piece-6/QuotesApi`)

| | |
|---|---|
| Request | `{ author, text }` (`CreateQuoteRequest`) |
| Rules | Both **trimmed**, then required; `author` ≤ 200, `text` ≤ 1000 (`Domain/Quote.cs`); no minimum |
| 201 | `{ id, author, text }` + `Location: /api/quotes/{id}` |
| 400 | ValidationProblem `errors.author / errors.text / errors.owner` |
| 401 / 403 | Bearer token with the `quotes.write` scope (`Policies.CanEditQuotes`) |

## What changed in piece-2 (starting from a copy of piece-1)

Only the form component changed. The dashboard, service, model, proxy and styles are byte-for-byte the same as piece-1.

| File | Change |
|---|---|
| `src/app/create-quote/create-quote.component.ts` | **Rewritten for Signal Forms.** `model = signal<CreateQuoteRequest>()` + `form(model, schema, { submission })`. Validation via `validate()` rules (trimmed required / trimmed max length), `readonly()` rule while submitting, `submit()` action does the POST and returns server field errors, `focusBoundControl()` for focus. No `FormBuilder`, no `viewChild`, no `submitted` flag, no double-submit guard (all built in) |
| `src/app/create-quote/create-quote.component.html` | `[formGroup]` + `(ngSubmit)` → `[formRoot]="quoteForm"`; `formControlName` → `[formField]="quoteForm.author/text"`; manual `[readonly]` and `#authorInput/#textInput` removed. Labels, ids, `aria-*`, live regions **unchanged** |
| `src/app/create-quote/create-quote-errors.ts` | **New.** `describeCreateError()` moved out of the component, unchanged, so the component diff only shows the forms change |
| `src/app/create-quote/create-quote.component.spec.ts` | Piece-1's tests ported (same DOM assertions = same behaviour), plus pristine/dirty/touched, model binding, and "no native `maxlength`/`required`" tests: 22 tests |
| `create-quote.component.css` | Unchanged |

## Screenshots (live against the Week-1 API on :5235)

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

## How to run

Same as piece-1, from the piece-2 folder:

```powershell
# 1) Week-1 API (terminal 1)
cd D:\thinkSchool\day-5\piece-6\QuotesApi
dotnet run --launch-profile http          # "Now listening on: http://localhost:5235"

# 2) Token (terminal 2): seed user from `dotnet user-secrets list` in the API folder
$r = Invoke-RestMethod -Method Post http://localhost:5235/api/auth/login `
       -ContentType application/json -Body '{"email":"<seed email>","password":"<seed password>"}'
$env:QUOTES_API_TOKEN = $r.access_token

# 3) Angular app (same terminal 2)
cd D:\thinkSchool\day-14\piece-2\quotes-dashboard
npm install                                # first time only
npm start                                  # open http://localhost:4200

# Tests / build: from PowerShell with an upper-case D:\ path
npx ng test --watch=false                  # 42 tests
npx ng build
```

Stop piece-1's `npm start` first: both use port 4200.

## Commit and PR (manual)

```powershell
cd D:\thinkSchool
git checkout -b day-14-piece-2-signal-forms
git add day-14/piece-2
git status                                 # only day-14/piece-2 files (no node_modules/dist)
git commit -m "Day 14 piece 2: create-quote form rebuilt with Signal Forms preview"
git push -u origin day-14-piece-2-signal-forms
gh pr create --base main --title "Day 14 piece 2: Signal Forms create-quote form" --body "Same create-quote form as piece-1 rebuilt on @angular/forms/signals (form/formField/formRoot/submit) against POST /api/quotes { author, text }. Trim-aware validate() rules instead of built-in required()/maxLength(). See day-14/piece-2/SUBMISSION.md for the comparison and verification."
```

If piece-1 isn't merged yet, branch from the piece-1 branch instead (`git checkout day-14-piece-1-reactive-forms-a11y` first), or merge piece-1 first.
