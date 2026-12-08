import { Component, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { catchError, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { problemMessage } from '../../core/errors';
import { Role } from '../../core/models';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule],
  template: `
    <main class="login">
      <form class="card login-card" [formGroup]="form" (ngSubmit)="submit()">
        <h1>EcoTrack</h1>
        <p class="muted">Waste manifests and environmental compliance.</p>

        @if (tenants() === null) {
          <p class="muted">Loading demo companies...</p>
        } @else if (tenants()!.length === 0) {
          <p class="error" role="alert">Demo sign-in is not available. In production you sign in with Microsoft Entra ID.</p>
        } @else {
          <label>Company
            <select formControlName="tenantId">
              @for (t of tenants(); track t.id) { <option [value]="t.id">{{ t.name }}</option> }
            </select>
          </label>
          <label>Role
            <select formControlName="role">
              <option value="Viewer">Viewer: can read</option>
              <option value="Manager">Manager: can create and submit</option>
              <option value="Admin">Admin: can approve and delete</option>
            </select>
          </label>
          @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
          <button class="btn primary" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Signing in...' : 'Sign in to the demo' }}</button>
          <p class="muted small">Local demo sign-in. Each company only ever sees its own data.</p>
        }
      </form>
    </main>
  `,
})
export class Login {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly tenants = toSignal(this.api.tenants().pipe(catchError(() => of([]))), { initialValue: null });
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = inject(FormBuilder).nonNullable.group({
    tenantId: ['', Validators.required],
    role: ['Admin' as Role, Validators.required],
  });

  constructor() {
    // preselect the first company once the list arrives
    effect(() => {
      const first = this.tenants()?.[0];
      if (first && !this.form.controls.tenantId.value) this.form.controls.tenantId.setValue(first.id);
    });
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid) return;
    this.busy.set(true); this.error.set('');
    try {
      const { tenantId, role } = this.form.getRawValue();
      await this.auth.login(tenantId, role);
      await this.router.navigateByUrl('/dashboard');
    } catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }
}
