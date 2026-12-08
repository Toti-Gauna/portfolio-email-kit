import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { Me } from './models';

const me = (role: Me['role']): Me => ({ userId: 'u1', name: 'Test', role, tenantId: 't1', tenantName: 'Verde' });

describe('AuthService, interceptor and role signals', () => {
  let http: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });
  afterEach(() => http.verify());

  async function loginAs(role: 'Viewer' | 'Manager' | 'Admin'): Promise<void> {
    const done = auth.login('t1', role);
    http.expectOne('/api/dev/token').flush({ accessToken: 'tok', expiresAt: '2030-01-01' });
    await Promise.resolve(); await Promise.resolve();
    http.expectOne('/api/me').flush(me(role));
    await done;
  }

  it('stores the token and loads the profile on login', async () => {
    await loginAs('Manager');
    expect(auth.isAuthenticated()).toBe(true);
    expect(sessionStorage.getItem('ecotrack.token')).toBe('tok');
    expect(auth.me()?.tenantName).toBe('Verde');
  });

  it.each([
    ['Viewer', false, false],
    ['Manager', true, false],
    ['Admin', true, true],
  ] as const)('%s: canWrite=%s isAdmin=%s', async (role, canWrite, isAdmin) => {
    await loginAs(role);
    expect(auth.canWrite()).toBe(canWrite);
    expect(auth.isAdmin()).toBe(isAdmin);
  });

  it('sends the bearer token only to the API', async () => {
    await loginAs('Admin');
    const client = TestBed.inject(HttpClient);
    client.get('/api/facilities').subscribe();
    expect(http.expectOne('/api/facilities').request.headers.get('Authorization')).toBe('Bearer tok');
    client.get('https://example.com/other').subscribe();
    expect(http.expectOne('https://example.com/other').request.headers.has('Authorization')).toBe(false);
  });

  it('signs the user out when the API answers 401', async () => {
    await loginAs('Admin');
    const nav = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    TestBed.inject(HttpClient).get('/api/manifests').subscribe({ error: () => undefined });
    http.expectOne('/api/manifests').flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(auth.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem('ecotrack.token')).toBeNull();
    expect(nav).toHaveBeenCalledWith('/login');
  });

  it('drops a stored token that the server no longer accepts on restore', async () => {
    sessionStorage.setItem('ecotrack.token', 'stale');
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const fresh = TestBed.inject(AuthService);
    const ctl = TestBed.inject(HttpTestingController);
    const restoring = fresh.restore();
    ctl.expectOne('/api/me').flush({}, { status: 401, statusText: 'Unauthorized' });
    await restoring;
    expect(fresh.isAuthenticated()).toBe(false);
  });
});
