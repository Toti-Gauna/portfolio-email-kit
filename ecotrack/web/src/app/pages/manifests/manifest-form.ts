import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, firstValueFrom, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { problemMessage } from '../../core/errors';
import { HAZARD_CLASSES, Manifest, WASTE_TYPES } from '../../core/models';

/** Create (route /manifests/new) or view/edit (route /manifests/:id). The id comes from the route through component input binding. */
@Component({
  selector: 'app-manifest-form',
  imports: [ReactiveFormsModule, RouterLink, DatePipe],
  template: `
    <p><a routerLink="/manifests">← Back to manifests</a></p>
    <h1>{{ isNew() ? 'New manifest' : (manifest()?.manifestNumber ?? 'Manifest') }}</h1>

    @if (loadError()) { <p class="error" role="alert">{{ loadError() }}</p> }
    @if (manifest(); as m) {
      <p>
        <span class="badge" [class]="'st-' + m.status">{{ m.status }}</span>
        <span class="muted"> Last updated {{ m.updatedAt | date: 'yyyy-MM-dd HH:mm' }}</span>
      </p>
      @if (m.reviewerNote) { <p class="note"><b>Reviewer note:</b> {{ m.reviewerNote }}</p> }
    }
    @if (readOnly()) { <p class="muted">This manifest cannot be edited{{ auth.canWrite() ? ' in its current status.' : ' with your role.' }}</p> }

    <form class="card form" [formGroup]="form" (ngSubmit)="save()">
      <label>Manifest number
        <input formControlName="manifestNumber" autocomplete="off" />
        @if (show('manifestNumber')) { <small class="error">Required, up to 40 characters.</small> }
      </label>
      <label>Facility
        <select formControlName="facilityId">
          <option value="">Select a facility</option>
          @for (f of facilities(); track f.id) { <option [value]="f.id">{{ f.name }} ({{ f.code }})</option> }
        </select>
        @if (show('facilityId')) { <small class="error">Choose a facility.</small> }
      </label>
      <label>Waste type
        <select formControlName="wasteType">@for (w of wasteTypes; track w) { <option [value]="w">{{ w }}</option> }</select>
      </label>
      <label>Hazard class
        <select formControlName="hazardClass">@for (h of hazardClasses; track h) { <option [value]="h">{{ h }}</option> }</select>
      </label>
      <label>Quantity (kg)
        <input type="number" step="0.1" formControlName="quantityKg" />
        @if (show('quantityKg')) { <small class="error">Must be greater than 0.</small> }
      </label>
      <label>Carrier
        <input formControlName="carrier" />
        @if (show('carrier')) { <small class="error">Required.</small> }
      </label>
      <label>Manifest date
        <input type="date" formControlName="manifestDate" />
        @if (show('manifestDate')) { <small class="error">Required.</small> }
      </label>

      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
      @if (conflict()) { <button class="btn" type="button" (click)="reloadLatest()">Load the latest version</button> }
      @if (!readOnly()) {
        <div class="row end">
          <a class="btn" routerLink="/manifests">Cancel</a>
          <button class="btn primary" type="submit" [disabled]="busy()">{{ busy() ? 'Saving...' : 'Save' }}</button>
        </div>
      }
    </form>
  `,
})
export class ManifestForm {
  /** Bound from the route parameter `:id`; undefined on /manifests/new. */
  readonly id = input<string>();

  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly wasteTypes = WASTE_TYPES;
  protected readonly hazardClasses = HAZARD_CLASSES;
  protected readonly facilities = toSignal(this.api.facilities().pipe(catchError(() => of([]))), { initialValue: [] });

  protected readonly manifest = signal<Manifest | null>(null);
  protected readonly loadError = signal('');
  protected readonly error = signal('');
  protected readonly conflict = signal(false);
  protected readonly busy = signal(false);

  protected readonly isNew = computed(() => !this.id());
  protected readonly readOnly = computed(() => {
    if (!this.auth.canWrite()) return true;
    const m = this.manifest();
    return !!m && m.status !== 'Draft' && m.status !== 'Rejected';
  });

  protected readonly form = inject(FormBuilder).nonNullable.group({
    manifestNumber: ['', [Validators.required, Validators.maxLength(40)]],
    facilityId: ['', Validators.required],
    wasteType: [WASTE_TYPES[0], Validators.required],
    hazardClass: [HAZARD_CLASSES[0], Validators.required],
    quantityKg: [0, [Validators.required, Validators.min(0.01)]],
    carrier: ['', [Validators.required, Validators.maxLength(120)]],
    manifestDate: [new Date().toISOString().slice(0, 10), Validators.required],
  });

  /** Runs on first render once inputs are bound. */
  ngOnInit(): void { void this.load(); }

  protected show(name: keyof typeof this.form.controls): boolean {
    const c = this.form.controls[name];
    return c.invalid && (c.touched || c.dirty);
  }

  private async load(): Promise<void> {
    const id = this.id();
    if (!id) return;
    try { this.apply(await firstValueFrom(this.api.manifest(id))); }
    catch (e) { this.loadError.set(problemMessage(e)); }
  }

  protected async reloadLatest(): Promise<void> { this.conflict.set(false); this.error.set(''); await this.load(); }

  private apply(m: Manifest): void {
    this.manifest.set(m);
    this.form.reset({ manifestNumber: m.manifestNumber, facilityId: m.facilityId, wasteType: m.wasteType, hazardClass: m.hazardClass, quantityKg: m.quantityKg, carrier: m.carrier, manifestDate: m.manifestDate.slice(0, 10) });
    if (this.readOnly()) this.form.disable(); else this.form.enable();
  }

  protected async save(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.readOnly()) return;
    this.busy.set(true); this.error.set(''); this.conflict.set(false);
    const current = this.manifest();
    const input = { ...this.form.getRawValue(), version: current?.version ?? 0 };
    try {
      if (current) await firstValueFrom(this.api.updateManifest(current.id, input));
      else await firstValueFrom(this.api.createManifest(input));
      await this.router.navigateByUrl('/manifests');
    } catch (e) {
      this.error.set(problemMessage(e));
      // 409 means someone else changed the record (or the number is taken): offer to reload only for existing records
      if (e instanceof HttpErrorResponse && e.status === 409 && current) this.conflict.set(true);
    } finally { this.busy.set(false); }
  }
}
