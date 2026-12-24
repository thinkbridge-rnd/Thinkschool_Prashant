import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding, withViewTransitions } from '@angular/router';

import { routes } from './app.routes';
import { API_INTERCEPTORS } from './http/interceptors';

// Angular 21 is zoneless by default: no zone.js polyfill and no
// provideZoneChangeDetection(). Change detection is scheduled by signal
// writes, template event listeners, and markForCheck()/AsyncPipe.
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Browsers without document.startViewTransition() just navigate, with no animation.
    provideRouter(
      routes,
      withComponentInputBinding(),
      withViewTransitions({ skipInitialTransition: true }),
    ),
    provideHttpClient(withFetch(), withInterceptors(API_INTERCEPTORS)),
  ],
};
