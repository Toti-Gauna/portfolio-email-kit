import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';
import { AuthService } from '../../core/auth.service';
import { ManifestForm } from './manifest-form';

describe('ManifestForm', () => {
  let http: HttpTestingController;
  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(AuthService).me.set({ userId: 'u', name: 'T', role: 'Manager', tenantId: 't', tenantName: 'Verde' });
  });

  it('does not call the API while the form is invalid', async () => {
    const fixture = TestBed.createComponent(ManifestForm);
    fixture.detectChanges();
    http.expectOne('/api/facilities').flush([{ id: 'f1', code: 'A', name: 'Plant A', address: null, active: true }]);
    (fixture.nativeElement.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    http.expectNone('/api/manifests');
    expect(fixture.nativeElement.textContent).toContain('Required');
    expect(fixture.nativeElement.textContent).toContain('Choose a facility');
  });

  it('posts a valid manifest', async () => {
    const fixture = TestBed.createComponent(ManifestForm);
    fixture.detectChanges();
    http.expectOne('/api/facilities').flush([{ id: 'f1', code: 'A', name: 'Plant A', address: null, active: true }]);
    const f = (fixture.componentInstance as unknown as { form: { patchValue(v: object): void } }).form;
    f.patchValue({ manifestNumber: 'VRD-9', facilityId: 'f1', quantityKg: 50, carrier: 'Acme', manifestDate: '2026-11-02' });
    (fixture.nativeElement.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const req = http.expectOne('/api/manifests');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toMatchObject({ manifestNumber: 'VRD-9', facilityId: 'f1', quantityKg: 50, version: 0 });
    req.flush({});
  });
});
