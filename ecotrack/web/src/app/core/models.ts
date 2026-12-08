export type Role = 'Viewer' | 'Manager' | 'Admin';
export type ManifestStatus = 'Draft' | 'Submitted' | 'Approved' | 'Rejected';
export type ReportStatus = 'Draft' | 'Approved';

export const WASTE_TYPES = ['Used oil', 'Solvents', 'Batteries', 'Sludge', 'Contaminated soil', 'Electronic waste', 'Medical waste', 'Construction debris', 'Paint and coatings', 'Fluorescent lamps'];
export const HAZARD_CLASSES = ['NonHazardous', 'Hazardous', 'Universal', 'Medical'];
export const STATUSES: ManifestStatus[] = ['Draft', 'Submitted', 'Approved', 'Rejected'];

export interface Me { userId: string; name: string | null; role: Role | null; tenantId: string | null; tenantName: string | null }
export interface TenantOption { id: string; name: string }
export interface TokenResponse { accessToken: string; expiresAt: string }

export interface Facility { id: string; code: string; name: string; address: string | null; active: boolean }

export interface Manifest {
  id: string; manifestNumber: string; facilityId: string; facilityName: string; wasteType: string; hazardClass: string;
  quantityKg: number; carrier: string; manifestDate: string; status: ManifestStatus; reviewerNote: string | null;
  slaBreached: boolean; version: number; updatedAt: string;
}
export interface ManifestInput { manifestNumber: string; facilityId: string; wasteType: string; hazardClass: string; quantityKg: number; carrier: string; manifestDate: string; version: number }
export interface ManifestQuery { status?: string; facilityId?: string; wasteType?: string; from?: string; to?: string; search?: string; sort?: string; page?: number; pageSize?: number }
export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }

export interface Dashboard {
  months: number; totalManifests: number; totalKg: number; hazardousKg: number; hazardousShare: number; slaBreached: number;
  byStatus: { status: ManifestStatus; count: number; quantityKg: number }[];
  byWasteType: { wasteType: string; count: number; quantityKg: number }[];
  byMonth: { month: string; count: number; quantityKg: number }[];
  topFacilities: { facility: string; count: number; quantityKg: number }[];
}

export interface RowError { row: number; manifestNumber: string | null; errors: string[] }
export interface ImportResult { batchId: string | null; fileName: string; dryRun: boolean; totalRows: number; validRows: number; importedRows: number; rejected: RowError[] }
export interface ImportBatch { id: string; fileName: string; totalRows: number; importedRows: number; rejectedRows: number; mode: 'DryRun' | 'Committed'; createdBy: string; createdAt: string }

export interface Finding { text: string; citations: string[] }
export interface ReportContent { summary: string; findings: Finding[]; insufficient: boolean; notice: string | null }
export interface ReportSummary { id: string; title: string; periodStart: string; periodEnd: string; status: ReportStatus; generator: string; createdBy: string; createdAt: string; approvedAt: string | null }
export interface Report extends ReportSummary { facilityId: string | null; approvedBy: string | null; content: ReportContent }
