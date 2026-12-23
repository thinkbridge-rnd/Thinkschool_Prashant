import { Routes } from '@angular/router';

import { signedInGuard, signedOutGuard } from './auth/auth.guards';
import { LoginComponent } from './auth/login.component';
import { QuotesComponent } from './quotes/quotes.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [signedOutGuard], title: 'Sign in · Quotes Dashboard' },
  { path: 'quotes', component: QuotesComponent, canActivate: [signedInGuard] },
  { path: '**', redirectTo: 'quotes' },
];
