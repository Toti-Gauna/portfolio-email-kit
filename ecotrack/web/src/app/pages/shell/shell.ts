import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/auth.service';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="topbar">
      <a class="brand" routerLink="/dashboard">EcoTrack</a>
      <nav aria-label="Main">
        <a routerLink="/dashboard" routerLinkActive="active">Dashboard</a>
        <a routerLink="/manifests" routerLinkActive="active">Manifests</a>
        @if (auth.canWrite()) { <a routerLink="/imports" routerLinkActive="active">CSV import</a> }
        <a routerLink="/reports" routerLinkActive="active">Reports</a>
      </nav>
      <div class="who">
        <span class="tenant">{{ auth.me()?.tenantName }}</span>
        <span class="pill">{{ auth.role() }}</span>
        <button class="btn link" type="button" (click)="auth.logout()">Sign out</button>
      </div>
    </header>
    <main class="page"><router-outlet /></main>
  `,
})
export class Shell {
  protected readonly auth = inject(AuthService);
}
