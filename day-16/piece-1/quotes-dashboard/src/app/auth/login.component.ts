import { Component, DestroyRef, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormField, FormRoot, form, readonly, validate } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { EmptyError, firstValueFrom } from 'rxjs';

import { AppError } from '../http/app-error';
import { AuthService } from './auth.service';

@Component({
  selector: 'app-login',
  imports: [FormField, FormRoot],
  templateUrl: './login.component.html',
  styleUrl: './login.component.css',
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  /** ?reason=expired, set when the API rejected the session. */
  readonly reason = input<string>();
  /** ?returnUrl=/quotes/5, set by signedInGuard. */
  readonly returnUrl = input<string>();

  readonly model = signal({ email: '', password: '' });
  readonly serverError = signal('');

  readonly loginForm = form(
    this.model,
    (path) => {
      // Same rule as the API: email not blank, password not empty (spaces in a password are allowed).
      validate(path.email, ({ value }) =>
        value().trim() === '' ? { kind: 'required', message: 'Email is required.' } : undefined,
      );
      validate(path.password, ({ value }) =>
        value() === '' ? { kind: 'required', message: 'Password is required.' } : undefined,
      );
      readonly(path.email, () => this.submitting());
      readonly(path.password, () => this.submitting());
    },
    {
      submission: {
        action: () => this.signIn(),
        onInvalid: () => this.loginForm[this.errorFor('email') ? 'email' : 'password']().focusBoundControl(),
      },
    },
  );

  submitting(): boolean {
    return this.loginForm().submitting();
  }

  errorFor(name: 'email' | 'password'): string | null {
    const field = this.loginForm[name]();
    return field.touched() ? (field.errors()[0]?.message ?? null) : null;
  }

  private async signIn(): Promise<undefined> {
    this.serverError.set('');
    const { email, password } = this.model();
    try {
      await firstValueFrom(
        this.auth.login(email.trim(), password).pipe(takeUntilDestroyed(this.destroyRef)),
        { defaultValue: undefined },
      );
      await this.router.navigateByUrl(this.destination());
    } catch (error: unknown) {
      if (error instanceof EmptyError) return;
      this.serverError.set(describeLoginError(error));
    }
    return undefined;
  }

  /** returnUrl comes from the address bar, so only accept a path inside this app that the router can read. */
  private destination(): string {
    const url: unknown = this.returnUrl(); // an array if the parameter is repeated
    if (typeof url !== 'string' || !/^\/(?![/\\])/.test(url)) return '/quotes';
    try {
      this.router.parseUrl(url);
      return url;
    } catch {
      return '/quotes';
    }
  }
}

function describeLoginError(error: unknown): string {
  if (!(error instanceof AppError)) return 'The Quotes API sent an answer this app can’t read.';
  // The :5158 API answers a wrong password with an EMPTY 401; the generic text for that is "session has ended".
  return error.kind === 'unauthorized' ? 'Invalid email or password.' : error.userMessage;
}
