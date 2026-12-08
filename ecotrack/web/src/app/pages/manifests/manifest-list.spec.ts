import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';
import { AuthService } from '../../core/auth.service';
import { Manifest, ManifestStatus, Me, Role } from '../../core/models';
import { ManifestList } from './manifest-list';

const row = (status: ManifestStatus, n: number): Manifest => ({
  id: `id${n}`, manifestNumber: `VRD-${n}`, facilityId: 'f1', facilityName: 'Plant A', wasteType: 'Used oil', hazardClass: 'Hazardous',
  quantityKg: 120, carrier: 'Acme', manifestDate: '2026-11-01', status, reviewerNote: null, slaBreached: false, version: 1, updatedAt: '2026-11-01T00:00:00Z',
});

describe('ManifestList', () => {
  let http: HttpTestingController;

  async function render(role: Role) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(AuthService).me.set({ userId: 'u', name: 'T', role, tenantId: 't', tenantName: 'Verde' } satisfies Me);
    const fixture = TestBed.createComponent(ManifestList);
    fixture.detectChanges();
    http.expectOne('/api/facilities').flush([]);
    await new Promise((r) => setTimeout(r, 300)); // filter debounce
    http.expectOne((r) => r.url === '/api/manifests').flush({ items: [row('Draft', 1), row('Submitted', 2), row('Approved', 3)], total: 3, page: 1, pageSize: 20 });
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }
  beforeEach(() => TestBed.resetTestingModule());

  const buttons = (el: HTMLElement) => Array.from(el.querySelectorAll('tbody button')).map((b) => b.textContent!.trim());

  it('lets a viewer read but not act', async () => {
    const el = await render('Viewer');
    expect(el.querySelectorAll('tbody tr').length).toBe(3);
    expect(buttons(el)).toEqual([]);
    expect(el.textContent).not.toContain('New manifest');
  });

  it('lets a manager submit drafts but not approve', async () => {
    const el = await render('Manager');
    expect(buttons(el)).toEqual(['Submit']);
    expect(el.textContent).toContain('New manifest');
  });

  it('lets an admin approve, reject and delete', async () => {
    const el = await render('Admin');
    expect(buttons(el)).toEqual(['Submit', 'Delete', 'Approve', 'Reject']);
  });
});
