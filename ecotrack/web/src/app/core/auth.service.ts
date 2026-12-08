import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiService } from './api.service';
import { Me, Role } from './models';

const TOKEN_KEY = 'ecotrack.token';

/**
 * Holds the session as signals. The token lives in sessionStorage (gone when the tab closes).
 * In production this service is the single place to swap for MSAL / Microsoft Entra ID sign-in:
 * the rest of the app only reads `token()`, `me()` and the role signals.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  readonly token = signal<string | null>(sessionStorage.getItem(TOKEN_KEY));
  readonly me = signal<Me | null>(null);

  readonly isAuthenticated = computed(() => this.token() !== null);
  readonly role = computed<Role | null>(() => this.me()?.role ?? null);
  readonly canWrite = computed(() => this.role() === 'Manager' || this.role() === 'Admin');
  readonly isAdmin = computed(() => this.role() === 'Admin');

  async login(tenantId: string, role: Role, name?: string): Promise<void> {
    const res = await firstValueFrom(this.api.devToken(tenantId, role, name));
    this.setToken(res.accessToken);
    this.me.set(await firstValueFrom(this.api.me()));
  }

  /** Called once at startup: if a token survived a page reload, load the profile; if it is no longer valid, drop it. */
  async restore(): Promise<void> {
    if (!this.token()) return;
    try { this.me.set(await firstValueFrom(this.api.me())); } catch { this.clear(); }
  }

  logout(): void {
    this.clear();
    void this.router.navigateByUrl('/login');
  }

  private setToken(token: string): void { sessionStorage.setItem(TOKEN_KEY, token); this.token.set(token); }
  private clear(): void { sessionStorage.removeItem(TOKEN_KEY); this.token.set(null); this.me.set(null); }
}
