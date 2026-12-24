import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, map, tap } from 'rxjs';

import { UnexpectedResponseShapeError } from '../services/quote.service';

export interface Session {
  email: string;
  accessToken: string;
  refreshToken: string;
  /** Epoch milliseconds, from the login response's expires_in (seconds). */
  expiresAt: number;
}

const STORAGE_KEY = 'quotes-dashboard.session';

/**
 * Sign-in state for the Week-1 API:
 *   POST /api/auth/login   { email, password }  -> 200 { access_token, refresh_token, expires_in }
 *                                                  401 ProblemDetails "Invalid email or password."
 *   POST /api/auth/logout  { refresh_token }    -> 204, and the access token stops working too
 *
 * sessionStorage: survives a reload, gone when the tab closes. Any script on the page can read it, so an
 * XSS bug would expose the token; an HttpOnly cookie would be safer but needs a change in the API.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly session = signal<Session | null>(readStoredSession());

  readonly email = computed(() => this.session()?.email ?? null);

  accessToken(): string | null {
    return this.session()?.accessToken ?? null;
  }

  /** A method, not a computed: it depends on the clock, which signals can't track. */
  isSignedIn(): boolean {
    const session = this.session();
    return session !== null && session.expiresAt > Date.now();
  }

  /** The API checks the credentials. Fails with an AppError. */
  login(email: string, password: string): Observable<void> {
    return this.http.post<unknown>('/api/auth/login', { email, password }).pipe(
      map((body) => toSession(body, email)),
      tap((session) => this.store(session)),
      map(() => undefined),
    );
  }

  /**
   * Signs out here at once, and asks the API to revoke the session. If the API can't be reached the user
   * is still signed out of this browser, and the token expires by itself.
   */
  signOut(): void {
    const refreshToken = this.session()?.refreshToken;
    this.store(null);
    void this.router.navigate(['/login']);
    if (refreshToken) {
      this.http.post('/api/auth/logout', { refresh_token: refreshToken }).subscribe({ error: () => undefined });
    }
  }

  /**
   * The API answered 401 to this token. Ignored unless it is still the current one: a slow request from an
   * earlier session must not sign out the user who has signed in since.
   */
  sessionRejected(token: string): void {
    if (this.accessToken() !== token) return;
    this.store(null);
    void this.router.navigate(['/login'], { queryParams: { reason: 'expired' } });
  }

  private store(session: Session | null): void {
    this.session.set(session);
    if (session) {
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    } else {
      sessionStorage.removeItem(STORAGE_KEY);
    }
  }
}

function toSession(body: unknown, email: string): Session {
  if (
    typeof body === 'object' &&
    body !== null &&
    'access_token' in body &&
    typeof body.access_token === 'string' &&
    'refresh_token' in body &&
    typeof body.refresh_token === 'string' &&
    'expires_in' in body &&
    typeof body.expires_in === 'number'
  ) {
    return {
      email,
      accessToken: body.access_token,
      refreshToken: body.refresh_token,
      expiresAt: Date.now() + body.expires_in * 1000,
    };
  }
  // Names the missing contract, not the body: it could contain a token.
  throw new UnexpectedResponseShapeError('login did not return access_token, refresh_token and expires_in.');
}

function readStoredSession(): Session | null {
  try {
    const value = JSON.parse(sessionStorage.getItem(STORAGE_KEY) ?? 'null') as Partial<Session> | null;
    return typeof value?.email === 'string' &&
      typeof value.accessToken === 'string' &&
      typeof value.refreshToken === 'string' &&
      typeof value.expiresAt === 'number'
      ? (value as Session)
      : null;
  } catch {
    return null; // not JSON: treat as signed out
  }
}
