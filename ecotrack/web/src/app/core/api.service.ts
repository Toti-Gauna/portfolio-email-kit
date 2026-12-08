import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Dashboard, Facility, ImportBatch, ImportResult, Manifest, ManifestInput, ManifestQuery, Me, Paged, Report, ReportSummary, TenantOption, TokenResponse,
} from './models';

export const API_URL = '/api';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // auth (development sign-in) and identity
  tenants(): Observable<TenantOption[]> { return this.http.get<TenantOption[]>(`${API_URL}/dev/tenants`); }
  devToken(tenantId: string, role: string, name?: string): Observable<TokenResponse> { return this.http.post<TokenResponse>(`${API_URL}/dev/token`, { tenantId, role, name }); }
  me(): Observable<Me> { return this.http.get<Me>(`${API_URL}/me`); }

  facilities(): Observable<Facility[]> { return this.http.get<Facility[]>(`${API_URL}/facilities`); }

  manifests(q: ManifestQuery): Observable<Paged<Manifest>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(q)) if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    return this.http.get<Paged<Manifest>>(`${API_URL}/manifests`, { params });
  }
  manifest(id: string): Observable<Manifest> { return this.http.get<Manifest>(`${API_URL}/manifests/${id}`); }
  createManifest(input: ManifestInput): Observable<Manifest> { return this.http.post<Manifest>(`${API_URL}/manifests`, input); }
  updateManifest(id: string, input: ManifestInput): Observable<Manifest> { return this.http.put<Manifest>(`${API_URL}/manifests/${id}`, input); }
  submitManifest(id: string): Observable<Manifest> { return this.http.post<Manifest>(`${API_URL}/manifests/${id}/submit`, {}); }
  approveManifest(id: string): Observable<Manifest> { return this.http.post<Manifest>(`${API_URL}/manifests/${id}/approve`, {}); }
  rejectManifest(id: string, note: string): Observable<Manifest> { return this.http.post<Manifest>(`${API_URL}/manifests/${id}/reject`, { note }); }
  deleteManifest(id: string): Observable<void> { return this.http.delete<void>(`${API_URL}/manifests/${id}`); }

  dashboard(months: number): Observable<Dashboard> { return this.http.get<Dashboard>(`${API_URL}/dashboard`, { params: { months } }); }

  importManifests(file: File, dryRun: boolean): Observable<ImportResult> {
    const body = new FormData();
    body.append('file', file, file.name);
    return this.http.post<ImportResult>(`${API_URL}/imports/manifests`, body, { params: { dryRun } });
  }
  importHistory(): Observable<ImportBatch[]> { return this.http.get<ImportBatch[]>(`${API_URL}/imports`); }
  importTemplate(): Observable<Blob> { return this.http.get(`${API_URL}/imports/template`, { responseType: 'blob' }); }

  reports(): Observable<ReportSummary[]> { return this.http.get<ReportSummary[]>(`${API_URL}/reports`); }
  report(id: string): Observable<Report> { return this.http.get<Report>(`${API_URL}/reports/${id}`); }
  generateReport(periodStart: string, periodEnd: string, facilityId: string | null): Observable<Report> { return this.http.post<Report>(`${API_URL}/reports/generate`, { periodStart, periodEnd, facilityId }); }
  approveReport(id: string): Observable<Report> { return this.http.post<Report>(`${API_URL}/reports/${id}/approve`, {}); }
  exportReport(id: string): Observable<Blob> { return this.http.get(`${API_URL}/reports/${id}/export`, { responseType: 'blob' }); }
}

/** Saves a blob through a temporary link. Authenticated downloads cannot use a plain href because they need the bearer token. */
export function downloadBlob(blob: Blob, filename: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url; a.download = filename; a.click();
  URL.revokeObjectURL(url);
}
