import { HttpHeaders, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import axe from 'axe-core';

import { AUTHOR_MAX_LENGTH, Quote, TEXT_MAX_LENGTH } from '../models/quote.model';
import { CreateQuoteComponent } from './create-quote.component';

// Real Week-1 contract: POST /api/quotes { author, text } -> 201 QuoteResponse { id, author, text }.
const CREATED: Quote = { id: 9, author: 'Marcus Aurelius', text: 'You have power over your mind.' };

describe('CreateQuoteComponent, Signal Forms (POST /api/quotes)', () => {
  let fixture: ComponentFixture<CreateQuoteComponent>;
  let component: CreateQuoteComponent;
  let http: HttpTestingController;
  let emitted: Quote[];

  const el = () => fixture.nativeElement as HTMLElement;
  const author = () => el().querySelector('form input') as HTMLInputElement;
  const text = () => el().querySelector('form textarea') as HTMLTextAreaElement;
  const button = () => el().querySelector('button[type="submit"]') as HTMLButtonElement;
  const alert = () => el().querySelector('[role="alert"]') as HTMLElement;
  const status = () => el().querySelector('[role="status"]') as HTMLElement;
  // submit() is async (the action is a Promise): let its continuations run, then render.
  const render = async () => {
    for (let i = 0; i < 5; i++) await Promise.resolve();
    await fixture.whenStable();
  };
  const field = (name: 'author' | 'text') => component.quoteForm[name]();
  const postRequest = (): TestRequest => http.expectOne({ method: 'POST', url: '/api/quotes' });

  /** Type like a user: value + input event (+ blur to mark it touched). */
  function type(field: HTMLInputElement | HTMLTextAreaElement, value: string, blur = true): void {
    field.value = value;
    field.dispatchEvent(new Event('input'));
    if (blur) field.dispatchEvent(new Event('blur'));
  }

  async function submit(): Promise<void> {
    button().click(); // a real submit button click -> form submit -> [formRoot] -> submit(quoteForm)
    await render();
  }

  /** The ids in aria-describedby, each resolved to the element it names (null if it doesn't exist). */
  function describedBy(field: HTMLElement): (HTMLElement | null)[] {
    return (field.getAttribute('aria-describedby') ?? '')
      .split(/\s+/)
      .filter(Boolean)
      .map((id) => document.getElementById(id));
  }

  async function expectNoAxeViolations(): Promise<void> {
    // color-contrast needs real layout, which jsdom doesn't have: checked in the browser instead.
    const result = await axe.run(el(), { rules: { 'color-contrast': { enabled: false } } });
    expect(result.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`)).toEqual([]);
  }

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [CreateQuoteComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(CreateQuoteComponent);
    component = fixture.componentInstance;
    http = TestBed.inject(HttpTestingController);
    emitted = [];
    component.created.subscribe((quote) => emitted.push(quote));
    await render();
  });

  afterEach(() => http.verify());

  // ---------- 1, 2: creation and the empty state ----------

  it('creates, with an empty form and no errors shown before any interaction', () => {
    expect(component).toBeTruthy();
    expect(component.model()).toEqual({ author: '', text: '' });
    expect(component.quoteForm().invalid()).toBe(true); // empty is invalid...
    expect(el().querySelectorAll('.field__error').length).toBe(0); // ...but says nothing yet
    expect(author().getAttribute('aria-invalid')).toBe('false');
    expect(text().getAttribute('aria-invalid')).toBe('false');
    expect(alert().textContent?.trim()).toBe('');
    http.expectNone('/api/quotes');
  });

  it('a11y wiring: every control has a <label for>, unique ids, and aria-describedby that resolves', () => {
    for (const field of [author(), text()]) {
      const label = el().querySelector(`label[for="${field.id}"]`);
      expect(label, `label for #${field.id}`).not.toBeNull();
      expect(field.getAttribute('aria-required')).toBe('true');
      expect(describedBy(field).every((target) => target !== null)).toBe(true);
    }
    expect(el().querySelector(`label[for="${author().id}"]`)?.textContent).toContain('Author');
    expect(el().querySelector(`label[for="${text().id}"]`)?.textContent).toContain('Quote text');

    const ids = Array.from(el().querySelectorAll('[id]'), (node) => node.id);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it('two instances on one page never share ids', () => {
    const second = TestBed.createComponent(CreateQuoteComponent);
    second.detectChanges();
    const secondAuthor = (second.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;
    expect(secondAuthor.id).not.toBe(author().id);
  });

  it('axe: no violations when empty', async () => {
    await expectNoAxeViolations();
  });

  // ---------- Signal Forms interaction state: pristine / dirty / touched ----------

  it('interaction state: pristine -> dirty on input -> touched on blur; errors wait for touched', async () => {
    expect(field('author').dirty()).toBe(false);
    expect(field('author').touched()).toBe(false);

    type(author(), '', false); // input only, no blur
    await render();
    expect(field('author').dirty()).toBe(true);
    expect(field('author').touched()).toBe(false);
    expect(field('author').invalid()).toBe(true); // the validator fires...
    expect(el().textContent).not.toContain('Author is required.'); // ...but stays quiet until touched

    author().dispatchEvent(new Event('blur'));
    await render();
    expect(field('author').touched()).toBe(true);
    expect(el().textContent).toContain('Author is required.');
    expect(field('text').touched()).toBe(false); // the other field is untouched
  });

  it('the model is the request body: typing writes straight into model()', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await render();
    expect(component.model()).toEqual({ author: 'Seneca', text: 'Begin at once to live.' });
  });

  it('no native maxlength/required attributes: a long paste is not silently truncated, no browser bubbles', async () => {
    expect(author().hasAttribute('maxlength')).toBe(false);
    expect(text().hasAttribute('maxlength')).toBe(false);
    expect(author().hasAttribute('required')).toBe(false);
    expect(el().querySelector('form')?.hasAttribute('novalidate')).toBe(true);
  });

  // ---------- 3: required ----------

  it('required: shows the error after the field is touched, and wires aria-invalid + aria-describedby to it', async () => {
    type(author(), '');
    await render();

    expect(author().getAttribute('aria-invalid')).toBe('true');
    const targets = describedBy(author());
    expect(targets.every((target) => target !== null)).toBe(true);
    expect(targets.map((target) => target?.textContent ?? '').join(' ')).toContain('Author is required.');
    // The untouched field stays quiet.
    expect(text().getAttribute('aria-invalid')).toBe('false');
  });

  it('required: whitespace only counts as missing, as the API trims before checking', async () => {
    type(text(), '    ');
    await render();
    expect(el().textContent).toContain('Quote text is required.');
  });

  // ---------- 4: length limits from Domain/Quote.cs ----------

  it(`max length: author ${AUTHOR_MAX_LENGTH} is fine, ${AUTHOR_MAX_LENGTH + 1} is an error`, async () => {
    type(author(), 'a'.repeat(AUTHOR_MAX_LENGTH));
    await render();
    expect(field('author').valid()).toBe(true);

    type(author(), 'a'.repeat(AUTHOR_MAX_LENGTH + 1));
    await render();
    expect(el().textContent).toContain(`Author must be ${AUTHOR_MAX_LENGTH} characters or fewer (it has ${AUTHOR_MAX_LENGTH + 1}).`);
    expect(author().getAttribute('aria-invalid')).toBe('true');
  });

  it(`max length: text ${TEXT_MAX_LENGTH} is fine, ${TEXT_MAX_LENGTH + 1} is an error`, async () => {
    type(text(), 'x'.repeat(TEXT_MAX_LENGTH));
    await render();
    expect(field('text').valid()).toBe(true);

    type(text(), 'x'.repeat(TEXT_MAX_LENGTH + 1));
    await render();
    expect(el().textContent).toContain(`Quote text must be ${TEXT_MAX_LENGTH} characters or fewer`);
  });

  it('max length: surrounding spaces do not count, matching the API (it trims first)', async () => {
    type(author(), `  ${'a'.repeat(AUTHOR_MAX_LENGTH)}  `);
    await render();
    expect(field('author').valid()).toBe(true);
    expect(el().textContent).toContain(`${AUTHOR_MAX_LENGTH} of ${AUTHOR_MAX_LENGTH} used.`);
  });

  // ---------- 5, 12: invalid submission and focus ----------

  it('invalid submit: sends nothing, shows every error, focuses the FIRST invalid field', async () => {
    await submit();

    http.expectNone('/api/quotes');
    expect(el().textContent).toContain('Author is required.');
    expect(el().textContent).toContain('Quote text is required.');
    expect(document.activeElement).toBe(author());
    expect(author().getAttribute('aria-invalid')).toBe('true');
    await expectNoAxeViolations();
  });

  it('invalid submit: when only the text is wrong, focus goes to the text', async () => {
    type(author(), 'Seneca');
    await submit();
    http.expectNone('/api/quotes');
    expect(document.activeElement).toBe(text());
  });

  // ---------- 6, 7, 11: valid submission, success, reset ----------

  it('valid submit: POSTs exactly { author, text } (trimmed), then resets and announces success', async () => {
    type(author(), '  Marcus Aurelius ');
    type(text(), 'You have power over your mind. ');
    await submit();

    const req = postRequest();
    expect(req.request.body).toEqual({ author: 'Marcus Aurelius', text: 'You have power over your mind.' });
    expect(Object.keys(req.request.body as object).sort()).toEqual(['author', 'text']);

    req.flush(CREATED, { status: 201, statusText: 'Created' });
    await render();

    expect(emitted).toEqual([CREATED]);
    expect(status().textContent).toContain('Quote #9 by Marcus Aurelius was added.');
    expect(component.model()).toEqual({ author: '', text: '' });
    expect(author().value).toBe('');
    // reset() also clears the interaction state: back to pristine + untouched.
    expect(field('author').dirty()).toBe(false);
    expect(field('author').touched()).toBe(false);
    // A fresh, untouched form: no "required" errors right after a success.
    expect(el().querySelectorAll('.field__error').length).toBe(0);
    expect(author().getAttribute('aria-invalid')).toBe('false');
  });

  // ---------- 9, 10: submitting state and duplicate prevention ----------

  it('submitting: busy button (aria-disabled, keeps focus), read-only fields, status text', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    button().focus();
    await submit();

    const req = postRequest();
    expect(button().getAttribute('aria-disabled')).toBe('true');
    expect(button().textContent).toContain('Saving…');
    expect(document.activeElement).toBe(button()); // not dropped to <body>
    expect(author().readOnly).toBe(true);
    expect(text().readOnly).toBe(true);
    expect(status().textContent).toContain('Saving your quote…');
    // Regression: aria-busy on an ancestor makes screen readers swallow this status update.
    expect(status().closest('[aria-busy="true"]')).toBeNull();
    expect(alert().closest('[aria-busy="true"]')).toBeNull();

    req.flush(CREATED, { status: 201, statusText: 'Created' });
    await render();
    expect(button().getAttribute('aria-disabled')).toBeNull();
    expect(author().readOnly).toBe(false);
  });

  it('duplicate submit: pressing again while saving sends no second POST', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await submit();
    await submit();
    el().querySelector('form')?.dispatchEvent(new Event('submit', { cancelable: true }));

    const requests = http.match({ method: 'POST', url: '/api/quotes' });
    expect(requests.length).toBe(1);
    requests[0].flush(CREATED, { status: 201, statusText: 'Created' });
  });

  // ---------- 8: server errors ----------

  it('server error 500: alert region explains it, values are kept for a retry, button describes the error', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await submit();

    postRequest().flush(
      { title: 'An unexpected error occurred.', status: 500 },
      {
        status: 500,
        statusText: 'Internal Server Error',
        headers: new HttpHeaders({ 'Content-Type': 'application/problem+json' }),
      },
    );
    await render();

    expect(alert().textContent).toContain('Couldn’t save the quote.');
    expect(alert().textContent).toContain('returned 500');
    expect(button().getAttribute('aria-describedby')).toBe(alert().id);
    expect(component.model()).toEqual({ author: 'Seneca', text: 'Begin at once to live.' });
    expect(emitted).toEqual([]);

    // Retry works.
    await submit();
    postRequest().flush(CREATED, { status: 201, statusText: 'Created' });
    await render();
    expect(alert().textContent?.trim()).toBe('');
    expect(button().getAttribute('aria-describedby')).toBeNull();
  });

  it('API down (proxy 500 text/plain): says the API is not responding', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await submit();
    postRequest().flush('Error occurred while trying to proxy', {
      status: 500,
      statusText: 'Internal Server Error',
      headers: new HttpHeaders({ 'Content-Type': 'text/plain' }),
    });
    await render();
    expect(alert().textContent).toContain('not responding');
  });

  it('401 (no token): explains that creating needs the quotes.write scope', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await submit();
    postRequest().flush(null, { status: 401, statusText: 'Unauthorized' });
    await render();
    expect(alert().textContent).toContain('Not signed in (401)');
    expect(alert().textContent).toContain('quotes.write');
  });

  it('403 problem+json: shows the API title', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await submit();
    postRequest().flush(
      { title: 'Quotes can only be created on behalf of a user.', status: 403 },
      { status: 403, statusText: 'Forbidden' },
    );
    await render();
    expect(alert().textContent).toContain('Quotes can only be created on behalf of a user');
  });

  it('400 ValidationProblem: field messages land on their fields, focus moves to the first one', async () => {
    type(author(), 'Seneca');
    type(text(), 'Begin at once to live.');
    await submit();
    postRequest().flush(
      {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { text: ['Text cannot exceed 1000 characters.'], owner: ['Owner is required.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await render();

    expect(text().getAttribute('aria-invalid')).toBe('true');
    expect(describedBy(text()).map((t) => t?.textContent ?? '').join(' ')).toContain('Text cannot exceed 1000 characters.');
    expect(document.activeElement).toBe(text());
    // Non-field errors ("owner") go to the alert region.
    expect(alert().textContent).toContain('Owner is required.');

    // Editing the field clears the server message.
    type(text(), 'Begin at once to live!');
    await render();
    expect(text().getAttribute('aria-invalid')).toBe('false');
  });
});
