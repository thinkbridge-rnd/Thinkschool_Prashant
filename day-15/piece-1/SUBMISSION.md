# Day 15 · Piece 1: HttpClient + interceptors (submission)

The Angular quotes dashboard now signs in to my real Week-1 API (`day-5/piece-6/QuotesApi`, `http://localhost:5235`) through three functional interceptors. The API contract was pinned by tests before any UI was written.

---

## (1) My brief to the agent

````markdown
# Day 15 · Piece 1: HttpClient + functional interceptors, plus login and sign out

Work in day-15/piece-1. quotes-dashboard is a copy of day-14/piece-2. Do not change the API.

## Step 1: the contract, green BEFORE any UI
Write characterization tests against the real API in day-5/piece-6/QuotesApi: host it, don't mock it.
Use a throwaway local database, and never contact Azure or Key Vault. Assert raw JSON, not the C# records. Pin:
- GET /api/quotes?page=N&size=N: the real shape. Quotes are { id, author, text }; check what wraps them.
- a real 4xx: status, content type and body (ValidationProblemDetails). Check which 4xx have NO body.
- POST /api/auth/login and /api/auth/logout: exact field names, and wrong credentials.
The Angular specs must use the recorded responses, not hand-written ones.

## Step 2: functional interceptors
- auth: Bearer token, only to our own /api, never to /api/auth/*. A 401 ends the session.
- retry: GET/HEAD only, exponential backoff, only when the API did not answer. Never POST.
- errors: ProblemDetails -> one typed AppError with a friendly message. Components stop using HttpErrorResponse.
Explain the order.

## Step 3: UI
- /login checks the credentials with the API. /quotes needs a session.
- Sign out on the quotes page: revoke the session in the API, then go back to /login.

## Verify
Run it in a browser against the real API: loading, empty, error, a 4xx as a friendly message, wrong password,
revoked session, API stopped. Report what you got wrong, not only what passes.
````

---

## (2) The agent's output

### How the pieces fit

```
request  ->  errorInterceptor  ->  retryInterceptor  ->  authInterceptor  ->  /api
answer   <-  AppError          <-  retries (GET)     <-  401 ends session <-
```

`auth` and `retry` need the raw `HttpErrorResponse`, so the mapping to `AppError` happens last, once the retries are used up.

## (2a) Characterization tests

They compare the live answer with JSON files that the Angular specs import too, so both sides are held to the same contract.

### `contract-tests/QuotesContractTests.cs`

```csharp
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace QuotesApi.ContractTests;

/// <summary>
/// Characterization tests: they pin what the Week-1 API really sends today, as raw JSON (never through the
/// API's own C# records, so renaming a record property fails here).
///
/// The bodies live in quotes-dashboard/src/testing/contract/*.json, and the Angular specs import those same
/// files. An API change therefore fails here first; re-recording then fails the Angular specs that relied on it.
/// Re-record on purpose with:  $env:RECORD_CONTRACT = '1'; dotnet test
/// </summary>
public sealed class QuotesContractTests(Week1Api api) : IClassFixture<Week1Api>
{
    private const string Json = "application/json";
    private const string ProblemJson = "application/problem+json";

    // ---------- GET /api/quotes?page=N&size=N ----------

    [Fact]
    public async Task List_is_a_paged_envelope_whose_items_are_id_author_text()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes?page=1&size=2"); // no token: public to read
        await AssertBodyAsync(response, HttpStatusCode.OK, Json, "quotes-page.json");
    }

    [Fact]
    public async Task List_past_the_last_page_is_200_with_empty_items_not_404()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes?page=99&size=2");
        await AssertBodyAsync(response, HttpStatusCode.OK, Json, "quotes-empty-page.json");
    }

    [Fact]
    public async Task List_with_bad_paging_is_400_ValidationProblemDetails()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes?page=0&size=500");
        await AssertBodyAsync(response, HttpStatusCode.BadRequest, ProblemJson, "quotes-invalid-paging.400.json");
    }

    [Fact]
    public async Task A_500_is_a_ProblemDetails_body_labelled_application_json_not_problem_json()
    {
        // "abc" can't bind to int size. In Development that throws, and ExceptionMiddleware answers 500.
        var response = await api.CreateClient().GetAsync("/api/quotes?page=1&size=abc");
        await AssertBodyAsync(response, HttpStatusCode.InternalServerError, Json, "server-error.500.json");
    }

    // ---------- GET /api/quotes/{id} ----------

    [Fact]
    public async Task Detail_is_id_author_text()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes/1");
        await AssertBodyAsync(response, HttpStatusCode.OK, Json, "quote.json");
    }

    [Fact]
    public async Task Missing_quote_is_404_with_an_EMPTY_body_not_ProblemDetails()
    {
        var response = await api.CreateClient().GetAsync("/api/quotes/999999");
        await AssertEmptyAsync(response, HttpStatusCode.NotFound);
    }

    // ---------- POST /api/quotes ----------

    [Fact]
    public async Task Create_is_201_with_the_quote_and_its_Location()
    {
        Assert.Equal("/api/quotes/1", api.CreatedResponse.Headers.Location?.ToString());
        await AssertBodyAsync(api.CreatedResponse, HttpStatusCode.Created, Json, "quote.json");
    }

    [Fact]
    public async Task Create_with_blank_fields_is_400_ValidationProblemDetails_keyed_by_field()
    {
        using var client = await api.SignedInClientAsync();
        var response = await client.PostAsJsonAsync("/api/quotes", new { author = "  ", text = "" });
        await AssertBodyAsync(response, HttpStatusCode.BadRequest, ProblemJson, "create-invalid.400.json");
    }

    [Fact]
    public async Task Create_without_a_token_is_401_with_an_EMPTY_body()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/quotes", new { author = "A", text = "B" });
        await AssertEmptyAsync(response, HttpStatusCode.Unauthorized);
        Assert.Contains(response.Headers.WwwAuthenticate, challenge => challenge.Scheme == "Bearer");
    }

    // ---------- /api/auth ----------

    [Fact]
    public async Task Login_returns_snake_case_tokens()
    {
        var body = await api.LoginAsync();

        Assert.Equal(["access_token", "refresh_token", "expires_in"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonValueKind.String, body.GetProperty("access_token").ValueKind);
        Assert.Equal(JsonValueKind.String, body.GetProperty("refresh_token").ValueKind);
        Assert.Equal(900, body.GetProperty("expires_in").GetInt32()); // seconds; appsettings.json: 15 minutes
    }

    [Theory] // the same answer for both, so the page can't say which one was wrong
    [InlineData(Week1Api.Email, "wrong-password")]
    [InlineData("nobody@example.com", Week1Api.Password)]
    public async Task Login_with_bad_credentials_is_401_ProblemDetails(string email, string password)
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password });
        await AssertBodyAsync(response, HttpStatusCode.Unauthorized, ProblemJson, "login-rejected.401.json");
    }

    [Fact]
    public async Task Login_with_a_missing_password_is_400_ValidationProblemDetails()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = Week1Api.Email, password = "" });
        await AssertBodyAsync(response, HttpStatusCode.BadRequest, ProblemJson, "login-invalid.400.json");
    }

    [Fact]
    public async Task Logout_is_204_and_the_old_access_token_stops_working()
    {
        var login = await api.LoginAsync();
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", login.GetProperty("access_token").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        var logout = await client.PostAsJsonAsync("/api/auth/logout",
            new { refresh_token = login.GetProperty("refresh_token").GetString() });

        await AssertEmptyAsync(logout, HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    // ---------- helpers ----------

    private static async Task AssertEmptyAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
    }

    private static async Task AssertBodyAsync(
        HttpResponseMessage response, HttpStatusCode status, string mediaType, string file)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);

        var actual = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        if (actual is JsonObject body && body.ContainsKey("traceId"))
            body["traceId"] = "(different on every request)";

        var path = Path.Combine(ContractFolder(), file);
        if (Environment.GetEnvironmentVariable("RECORD_CONTRACT") == "1")
            await File.WriteAllTextAsync(path, Pretty(actual) + "\n");

        var pinned = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        Assert.Equal(Pretty(pinned), Pretty(actual)); // names, values, types and order
    }

    private static string Pretty(JsonNode node) => node.ToJsonString(new JsonSerializerOptions
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    private static string ContractFolder([CallerFilePath] string thisFile = "") =>
        Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "quotes-dashboard", "src", "testing", "contract");
}
```

### `contract-tests/Week1Api.cs`

```csharp
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Auth;
using QuotesApi.Infrastructure;

namespace QuotesApi.ContractTests;

/// <summary>
/// Boots the real Week-1 API (day-5/piece-6/QuotesApi) in memory, on a new database that is dropped
/// afterwards. The "Testing" environment loads no user secrets, so it never contacts Key Vault, Entra ID
/// or Application Insights.
/// </summary>
public sealed class Week1Api : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Email = "reader@example.com";
    public const string Password = "Contract-Test-Only-1";

    // Another local server: $env:CONTRACT_SQLSERVER = '(localdb)\MSSQLLocalDB'
    private static readonly string SqlServer =
        Environment.GetEnvironmentVariable("CONTRACT_SQLSERVER") ?? @"localhost\SQLEXPRESS";

    private readonly string _database = $"QuotesContract_{Guid.NewGuid():N}";

    /// <summary>The 201 from creating quote #1, kept because creating it again would change the list.</summary>
    public HttpResponseMessage CreatedResponse { get; private set; } = null!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Quotes",
            $"Server={SqlServer};Database={_database};Trusted_Connection=True;TrustServerCertificate=True");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("EntraId:TenantId", "");
        builder.UseSetting("EntraId:ClientId", "");
        // The default in Development, which is how the API runs next to `ng serve`.
        builder.ConfigureServices(services =>
            services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true));
    }

    public async Task InitializeAsync()
    {
        using (var scope = Services.CreateScope()) // first use of Services starts the app and runs its migrations
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await DevelopmentUserSeeder.SeedAsync(users, Email, Password, CancellationToken.None);
        }

        using var client = await SignedInClientAsync();
        CreatedResponse = await client.PostAsJsonAsync("/api/quotes",
            new { author = "Seneca", text = "Begin at once to live." });
        await client.PostAsJsonAsync("/api/quotes", new { author = "Ada Lovelace", text = "The more I study, the more insatiable I feel." });
        await client.PostAsJsonAsync("/api/quotes", new { author = "Grace Hopper", text = "We have always done it this way." });
    }

    public async Task<JsonElement> LoginAsync()
    {
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = Email, password = Password });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public async Task<HttpClient> SignedInClientAsync()
    {
        var login = await LoginAsync();
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login.GetProperty("access_token").GetString());
        return client;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<QuotesDbContext>().Database.EnsureDeletedAsync();
        await DisposeAsync();
    }
}
```

## (2b) Functional interceptors

### `quotes-dashboard/src/app/http/interceptors.ts`

```ts
import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { InjectionToken, inject } from '@angular/core';
import { catchError, retry, throwError, timer } from 'rxjs';

import { AuthService } from '../auth/auth.service';
import { isUnavailable, toAppError } from './app-error';

export interface RetryPolicy {
  /** Extra attempts after the first one. */
  retries: number;
  /** Wait before the first retry; doubles each time. */
  baseDelayMs: number;
}

export const RETRY_POLICY = new InjectionToken<RetryPolicy>('RETRY_POLICY', {
  providedIn: 'root',
  factory: () => ({ retries: 2, baseDelayMs: 300 }),
});

/**
 * Adds "Authorization: Bearer ..." to our own API's requests.
 * Never to another origin (that would leak the token), and not to /api/auth/*: login and logout are
 * anonymous, and a 401 from login means "wrong password", not "session ended".
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.accessToken();
  if (token === null || !req.url.startsWith('/api/') || req.url.startsWith('/api/auth/')) {
    return next(req);
  }

  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } })).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        auth.sessionRejected(token);
      }
      return throwError(() => error);
    }),
  );
};

/**
 * Retries GET/HEAD with exponential backoff (300 ms, 600 ms, plus up to 20% jitter), and only when the
 * API never answered. Not POST: the first attempt may have been saved, so a retry could add the quote
 * twice. Not 4xx or the API's own 500: the same request would get the same answer.
 */
export const retryInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.method !== 'GET' && req.method !== 'HEAD') {
    return next(req);
  }

  const { retries, baseDelayMs } = inject(RETRY_POLICY);
  return next(req).pipe(
    retry({
      count: retries,
      delay: (error: unknown, attempt) =>
        error instanceof HttpErrorResponse && isUnavailable(error)
          ? timer(baseDelayMs * 2 ** (attempt - 1) * (1 + Math.random() * 0.2))
          : throwError(() => error),
    }),
  );
};

/** Turns every HttpErrorResponse into a typed AppError. */
export const errorInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(
    catchError((error: unknown) =>
      throwError(() => (error instanceof HttpErrorResponse ? toAppError(error) : error)),
    ),
  );

/**
 * Order matters. Requests go top to bottom, responses bottom to top:
 * auth and retry must see the raw HttpErrorResponse, so the mapping comes last on the way back,
 * and only once the retries are used up.
 */
export const API_INTERCEPTORS = [errorInterceptor, retryInterceptor, authInterceptor];
```

## (2c) Typed error mapping

### `quotes-dashboard/src/app/http/app-error.ts`

```ts
import { HttpErrorResponse } from '@angular/common/http';

/**
 * What went wrong, in the app's terms:
 *   unavailable   no usable answer: network down, gateway error, or the API is not running
 *   validation    400 ValidationProblemDetails (fieldErrors says which fields)
 *   unauthorized  401: wrong credentials, or no/expired/revoked token
 *   forbidden     403
 *   notFound      404
 *   rejected      any other 4xx
 *   server        5xx from the API itself
 *   unreadable    a 2xx whose body is not JSON (e.g. an HTML page from a wrong proxy target)
 */
export type AppErrorKind =
  | 'unavailable'
  | 'validation'
  | 'unauthorized'
  | 'forbidden'
  | 'notFound'
  | 'rejected'
  | 'server'
  | 'unreadable';

/** The only HTTP error the rest of the app sees: components never touch HttpErrorResponse. */
export class AppError extends Error {
  override readonly name = 'AppError';

  constructor(
    readonly kind: AppErrorKind,
    readonly status: number,
    /** Safe to show to the user as is. */
    readonly userMessage: string,
    /** ValidationProblemDetails.errors, e.g. { author: ['Author is required.'] }. Empty for other kinds. */
    readonly fieldErrors: Readonly<Record<string, readonly string[]>> = {},
    options?: ErrorOptions,
  ) {
    super(userMessage, options);
  }
}

/**
 * Maps a failed response to an AppError. The API's answers are not uniform (see contract-tests):
 * most 4xx are problem+json, but a 404 and a missing-token 401 have an EMPTY body, so every
 * status needs its own fallback text.
 */
export function toAppError(response: HttpErrorResponse): AppError {
  const { status } = response;
  const problem = readProblem(response.error);
  const make = (kind: AppErrorKind, message: string, fieldErrors?: Record<string, string[]>) =>
    new AppError(kind, status, message, fieldErrors, { cause: response });

  if (isUnavailable(response)) {
    return make('unavailable', 'The Quotes API is not responding. Check that it is running, then try again.');
  }
  if (status >= 200 && status < 300) {
    return make('unreadable', 'The Quotes API sent an answer this app can’t read.');
  }
  if (status >= 500) {
    // No API title here: a 5xx title describes the server's internals, not something the user can fix.
    return make('server', `The Quotes API returned ${status}: something went wrong on the server. Please try again later.`);
  }

  switch (status) {
    case 400: {
      const messages = Object.values(problem.errors).flat();
      return make(
        'validation',
        messages.length > 0 ? messages.join(' ') : (problem.title ?? 'The request was not valid.'),
        problem.errors,
      );
    }
    case 401:
      return make('unauthorized', problem.title ?? 'You are not signed in, or your session has ended. Please sign in again.');
    case 403:
      return make('forbidden', problem.title ?? 'Your account is not allowed to do this.');
    case 404:
      return make('notFound', problem.title ?? 'That item was not found.');
    default:
      return make('rejected', problem.title ?? `The Quotes API did not accept the request (${status}).`);
  }
}

/**
 * True when the API itself never answered, so trying again can help.
 * With the API stopped, the `ng serve` proxy answers 500 text/plain. The API's own 500 is JSON, but labelled
 * application/json, NOT problem+json (WriteAsJsonAsync overwrites the header), so only look for "json".
 */
export function isUnavailable(response: HttpErrorResponse): boolean {
  if (response.status === 500) {
    return !(response.headers.get('Content-Type') ?? '').includes('json');
  }
  return [0, 502, 503, 504].includes(response.status);
}

/** Reads ProblemDetails / ValidationProblemDetails defensively: the body may be null, text or anything else. */
function readProblem(body: unknown): { title?: string; errors: Record<string, string[]> } {
  if (typeof body !== 'object' || body === null) return { errors: {} };

  const title = 'title' in body && typeof body.title === 'string' ? body.title : undefined;
  const errors: Record<string, string[]> = {};
  if ('errors' in body && typeof body.errors === 'object' && body.errors !== null) {
    for (const [field, messages] of Object.entries(body.errors)) {
      if (!Array.isArray(messages)) continue;
      const texts = messages.filter((message): message is string => typeof message === 'string');
      if (texts.length > 0) errors[field] = texts;
    }
  }
  return { title, errors };
}
```

## (2d) Login and sign out

### `quotes-dashboard/src/app/auth/auth.service.ts`

```ts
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
```

### `quotes-dashboard/src/app/auth/auth.guards.ts`

```ts
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from './auth.service';

/** /quotes needs a session. This is for navigation only; the API does the real enforcement. */
export const signedInGuard: CanActivateFn = () =>
  inject(AuthService).isSignedIn() || inject(Router).createUrlTree(['/login']);

/** /login is pointless once signed in. */
export const signedOutGuard: CanActivateFn = () =>
  !inject(AuthService).isSignedIn() || inject(Router).createUrlTree(['/quotes']);
```

### `quotes-dashboard/src/app/auth/login.component.ts`

```ts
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
      await this.router.navigate(['/quotes']);
    } catch (error: unknown) {
      if (error instanceof EmptyError) return;
      this.serverError.set(
        error instanceof AppError ? error.userMessage : 'The Quotes API sent an answer this app can’t read.',
      );
    }
    return undefined;
  }
}
```

Tests for these: `quotes-dashboard/src/app/http/interceptors.spec.ts`, `quotes-dashboard/src/app/auth/login.spec.ts`, `quotes-dashboard/src/app/services/quote.service.spec.ts`.

---

## (3) Verification log

**Automated:** 14 contract tests against the real API, 74 Angular specs, production build clean.

### The contract, as the API really answers

| Request | Answer |
|---|---|
| `GET /api/quotes?page=1&size=2` | 200 `{ page, size, totalCount, totalPages, items: [{ id, author, text }] }`: an envelope, not a bare array |
| `GET /api/quotes?page=99&size=2` | 200 with `items: []`, not 404 |
| `GET /api/quotes?page=0&size=500` | 400 `application/problem+json`, `errors.page` and `errors.size` |
| `GET /api/quotes?page=1&size=abc` (Development) | 500, ProblemDetails body labelled `application/json` |
| `GET /api/quotes/999999` | 404, **empty body** |
| `POST /api/quotes`, blank fields | 400, `errors.author` and `errors.text` |
| `POST /api/quotes`, no token | 401, **empty body** |
| `POST /api/auth/login` | 200 `{ access_token, refresh_token, expires_in }` (snake_case, seconds) |
| `POST /api/auth/login`, wrong password or unknown email | 401 ProblemDetails, "Invalid email or password." for both |
| `POST /api/auth/logout` | 204, and the old access token then gets 401 |

### States exercised in Chrome against the live API

| State | What I saw |
|---|---|
| Signed out | `/quotes` redirects to `/login`; no API call |
| Wrong password | "Invalid email or password."; stays on `/login` |
| Empty | "No quotes yet" on a new database |
| Loading | Skeleton rows, also while a retry is waiting |
| Create | 201, the quote appears in the list |
| 400 | "Size must be between 1 and 100." The app never asks for 500 rows itself, so I rewrote `size=5` to `size=500` on the way out; the API's answer is real |
| 404 | "Quote #999999 was not found." |
| Session revoked elsewhere | The next POST gets 401; `/login` says "Your session has ended." |
| API stopped, GET | 3 attempts, 392 ms and 648 ms apart, then "The Quotes API is not responding." |
| API stopped, POST | **1** attempt, with a warning that the quote may not have been saved |
| Sign out | `/login`, storage cleared, old token gets 401, Back stays on `/login`; also works with the API stopped |

![Wrong password](quotes-dashboard/src/app/Images/piece1-2-wrong-password.png)

![Signed in, with Sign out](quotes-dashboard/src/app/Images/piece1-4-quotes-signed-in.png)

![A 400 as a friendly message](quotes-dashboard/src/app/Images/piece1-5-400-friendly.png)

![Session ended](quotes-dashboard/src/app/Images/piece1-6-session-ended.png)

![Loading during the backoff](quotes-dashboard/src/app/Images/piece1-7-loading.png)

![API stopped](quotes-dashboard/src/app/Images/piece1-8-api-down.png)

### The bug I caught

**With the API up and answering 400, the header badge said "Offline".** All tests were green; the screenshot of the live 400 showed it. The badge treated every list error as "no connection". That logic came from the day-13 dashboard, and the agent had wired the new typed errors in without updating it.

Fix: the badge says "Offline" only for `AppError.kind === 'unavailable'`, otherwise "Request failed". A new spec feeds in the recorded 400 and checks the badge.

**A wrong assumption, too.** The agent wrote that the API's own 500 is `application/problem+json`, copying a day-14 comment. The live answer is `application/json`, because `WriteAsJsonAsync` overwrites the content type set in `ExceptionMiddleware`. The code still worked, because it only looks for `json`. A stricter check for `problem+json` would have treated real server errors as "API not running" and retried them. The comment and test data are fixed, and a contract test now pins it.

### What breaks if the contract changes

I renamed `text` to `content` in the recorded files to see. Three contract tests fail (list, detail, create), and the Angular specs stop compiling: `Property 'text' does not exist`.

| Change | Effect in the app |
|---|---|
| `text` renamed | `toQuote()` rejects the body: a clear "can't read" error, not blank cards |
| `access_token` becomes `accessToken` | Login shows an error; no session with an undefined token |
| `errors` removed from the 400 | Still friendly (falls back to `title`), but messages no longer land on their fields |
| `errors` keys renamed (`author` to `writer`) | The message moves from the field to the form's alert |
| 401 used for "not allowed" instead of 403 | Users would be signed out by mistake |
| `POST` becomes safe to repeat (idempotency key) | Nothing breaks, but POST could then be retried |

### Known limits

- The token is in `sessionStorage`, which an XSS bug could read. An HttpOnly cookie is safer but needs an API change.
- The refresh token is only used to sign out. When the access token expires (30 minutes in Development), the next POST leads to `/login`, and the unsaved quote is lost.
- Reading quotes is public in the API. The login requirement on `/quotes` is the app's rule, not a security boundary.
