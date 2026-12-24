import { Routes } from '@angular/router';

import { signedInGuard, signedOutGuard } from './auth/auth.guards';
import { LoginComponent } from './auth/login.component';
import { QuotesComponent } from './quotes/quotes.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [signedOutGuard], title: 'Sign in · Quotes Dashboard' },
  { path: 'quotes', component: QuotesComponent, canActivate: [signedInGuard] },
  {
    path: 'quotes/:id', // the API's `id` field, as in GET /api/quotes/{id}
    // import(), never a static import: this is what puts the page in its own lazy chunk.
    loadComponent: () =>
      import('./quote-detail/quote-detail.component').then((m) => m.QuoteDetailComponent),
    canActivate: [signedInGuard],
  },
  { path: '**', redirectTo: 'quotes' },
];
