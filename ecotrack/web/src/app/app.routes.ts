import { Routes } from '@angular/router';
import { authGuard, writerGuard } from './core/guards';

export const routes: Routes = [
  { path: 'login', title: 'Sign in · EcoTrack', loadComponent: () => import('./pages/login/login').then((m) => m.Login) },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/shell/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', title: 'Dashboard · EcoTrack', loadComponent: () => import('./pages/dashboard/dashboard').then((m) => m.DashboardPage) },
      { path: 'manifests', title: 'Manifests · EcoTrack', loadComponent: () => import('./pages/manifests/manifest-list').then((m) => m.ManifestList) },
      { path: 'manifests/new', title: 'New manifest · EcoTrack', canActivate: [writerGuard], loadComponent: () => import('./pages/manifests/manifest-form').then((m) => m.ManifestForm) },
      { path: 'manifests/:id', title: 'Manifest · EcoTrack', loadComponent: () => import('./pages/manifests/manifest-form').then((m) => m.ManifestForm) },
      { path: 'imports', title: 'CSV import · EcoTrack', canActivate: [writerGuard], loadComponent: () => import('./pages/imports/imports').then((m) => m.ImportsPage) },
      { path: 'reports', title: 'Reports · EcoTrack', loadComponent: () => import('./pages/reports/reports').then((m) => m.ReportsPage) },
      { path: 'reports/:id', title: 'Report · EcoTrack', loadComponent: () => import('./pages/reports/report-detail').then((m) => m.ReportDetail) },
    ],
  },
  { path: '**', redirectTo: '' },
];
