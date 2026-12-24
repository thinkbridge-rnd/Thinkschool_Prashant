import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { provideApiTesting } from '../testing/http-testing';
import { App } from './app';
import { routes } from './app.routes';

describe('App', () => {
  it('starts on the login page when signed out, without calling the API', async () => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter(routes), ...provideApiTesting()] });
    const fixture = TestBed.createComponent(App);
    await TestBed.inject(Router).navigateByUrl('/');
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toBe('Sign in');
    TestBed.inject(HttpTestingController).verify();
  });
});
