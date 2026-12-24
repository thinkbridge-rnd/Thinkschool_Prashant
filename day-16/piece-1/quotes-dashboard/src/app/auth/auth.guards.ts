import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from './auth.service';

/**
 * /quotes and /quotes/:id need a session; otherwise go to /login, which returns to the requested URL.
 * This is for navigation only: the API must do the real enforcement (its quote GETs are public).
 */
export const signedInGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).isSignedIn() ||
  inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });

/** /login is pointless once signed in. */
export const signedOutGuard: CanActivateFn = () =>
  !inject(AuthService).isSignedIn() || inject(Router).createUrlTree(['/quotes']);
