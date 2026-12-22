import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withFetch } from '@angular/common/http';

// Angular 21 is zoneless by default: no zone.js polyfill and no
// provideZoneChangeDetection(). Change detection is scheduled by signal
// writes, template event listeners, and markForCheck()/AsyncPipe.
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(withFetch()),
  ],
};
