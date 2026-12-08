import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable, Subject, catchError, combineLatest, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { problemMessage } from '../../core/errors';
import { Manifest, ManifestStatus, Paged, STATUSES, WASTE_TYPES } from '../../core/models';

type ListState = { loading: boolean; error: string; page: Paged<Manifest> | null };

@Component({
  selector: 'app-manifest-list',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, DecimalPipe],
  template: `
    <div class="row between">
      <h1>Manifests</h1>
      @if (auth.canWrite()) { <a class="btn primary" routerLink="/manifests/new">New manifest</a> }
    </div>

    <form class="filters card" [formGroup]="filters" aria-label="Filters">
      <label>Search<input type="search" formControlName="search" placeholder="Number or carrier" /></label>
      <label>Status
        <select formControlName="status"><option value="">All</option>@for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }</select>
      </label>
      <label>Waste type
        <select formControlName="wasteType"><option value="">All</option>@for (w of wasteTypes; track w) { <option [value]="w">{{ w }}</option> }</select>
      </label>
      <label>Facility
        <select formControlName="facilityId"><option value="">All</option>@for (f of facilities(); track f.id) { <option [value]="f.id">{{ f.name }}</option> }</select>
      </label>
      <label>From<input type="date" formControlName="from" /></label>
      <label>To<input type="date" formControlName="to" /></label>
    </form>

    @if (actionError()) { <p class="error" role="alert">{{ actionError() }}</p> }
    @let s = state();
    @if (s.error) { <p class="error" role="alert">{{ s.error }}</p> }

    <div class="card table-wrap" [attr.aria-busy]="s.loading">
      <table>
        <thead>
          <tr>
            <th><button class="btn link" type="button" (click)="toggleSort('number')">Number {{ arrow('number') }}</button></th>
            <th><button class="btn link" type="button" (click)="toggleSort('date')">Date {{ arrow('date') }}</button></th>
            <th>Facility</th><th>Waste</th>
            <th class="num"><button class="btn link" type="button" (click)="toggleSort('quantity')">Kg {{ arrow('quantity') }}</button></th>
            <th>Status</th><th><span class="sr-only">Actions</span></th>
          </tr>
        </thead>
        <tbody>
          @for (m of s.page?.items ?? []; track m.id) {
            <tr>
              <td><a [routerLink]="['/manifests', m.id]">{{ m.manifestNumber }}</a></td>
              <td>{{ m.manifestDate | date: 'yyyy-MM-dd' }}</td>
              <td>{{ m.facilityName }}</td>
              <td>{{ m.wasteType }}<small class="muted"> {{ m.hazardClass }}</small></td>
              <td class="num">{{ m.quantityKg | number: '1.0-1' }}</td>
              <td>
                <span class="badge" [class]="'st-' + m.status">{{ m.status }}</span>
                @if (m.slaBreached) { <span class="badge warn" title="Waiting too long for review">late</span> }
                @if (m.reviewerNote) { <small class="muted block">{{ m.reviewerNote }}</small> }
              </td>
              <td class="actions">
                @if (auth.canWrite() && (m.status === 'Draft' || m.status === 'Rejected')) {
                  <button class="btn" type="button" (click)="submit(m)">Submit</button>
                }
                @if (auth.isAdmin() && m.status === 'Submitted') {
                  <button class="btn" type="button" (click)="approve(m)">Approve</button>
                  <button class="btn" type="button" (click)="startReject(m)">Reject</button>
                }
                @if (auth.isAdmin() && m.status === 'Draft') {
                  <button class="btn danger" type="button" (click)="remove(m)">Delete</button>
                }
              </td>
            </tr>
          } @empty {
            @if (!s.loading) { <tr><td colspan="7" class="muted center">No manifests match these filters.</td></tr> }
          }
        </tbody>
      </table>
    </div>

    @if (s.page; as p) {
      <nav class="row between" aria-label="Pagination">
        <span class="muted">{{ p.total }} manifests · page {{ p.page }} of {{ pages() }}</span>
        <span>
          <button class="btn" type="button" [disabled]="page() <= 1" (click)="page.set(page() - 1)">Previous</button>
          <button class="btn" type="button" [disabled]="page() >= pages()" (click)="page.set(page() + 1)">Next</button>
        </span>
      </nav>
    }

    @if (rejecting(); as target) {
      <div class="modal-backdrop">
        <form class="card modal" role="dialog" aria-modal="true" aria-labelledby="rej-title" (submit)="$event.preventDefault(); confirmReject()">
          <h2 id="rej-title">Reject {{ target.manifestNumber }}</h2>
          <label>Reason for the submitter
            <textarea rows="3" [value]="rejectNote()" (input)="rejectNote.set($any($event.target).value)" maxlength="500"></textarea>
          </label>
          <div class="row end">
            <button class="btn" type="button" (click)="rejecting.set(null)">Cancel</button>
            <button class="btn danger" type="submit" [disabled]="rejectNote().trim().length < 3">Reject</button>
          </div>
        </form>
      </div>
    }
  `,
})
export class ManifestList {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);
  protected readonly statuses = STATUSES;
  protected readonly wasteTypes = WASTE_TYPES;

  private readonly initial = this.route.snapshot.queryParamMap;
  protected readonly filters = inject(FormBuilder).nonNullable.group({
    search: [this.initial.get('search') ?? ''],
    status: [this.initial.get('status') ?? ''],
    wasteType: [''], facilityId: [''], from: [''], to: [''],
  });
  protected readonly page = signal(1);
  protected readonly sort = signal('-date');
  protected readonly actionError = signal('');
  protected readonly rejecting = signal<Manifest | null>(null);
  protected readonly rejectNote = signal('');
  private readonly reload = new Subject<void>();

  protected readonly facilities = toSignal(this.api.facilities().pipe(catchError(() => of([]))), { initialValue: [] });

  protected readonly state = toSignal(
    combineLatest([
      this.filters.valueChanges.pipe(startWith(this.filters.getRawValue()), debounceTime(250), map(() => this.filters.getRawValue()), distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b))),
      toObservable(this.page), toObservable(this.sort), this.reload.pipe(startWith(undefined)),
    ]).pipe(
      switchMap(([f, page, sort]) =>
        this.api.manifests({ ...f, page, pageSize: 20, sort }).pipe(
          map((p): ListState => ({ loading: false, error: '', page: p })),
          catchError((e) => of<ListState>({ loading: false, error: problemMessage(e), page: null })),
          startWith<ListState>({ loading: true, error: '', page: null }),
        )),
    ),
    { initialValue: { loading: true, error: '', page: null } as ListState },
  );

  protected readonly pages = computed(() => { const p = this.state().page; return p ? Math.max(1, Math.ceil(p.total / p.pageSize)) : 1; });

  constructor() {
    // changing a filter always goes back to the first page
    this.filters.valueChanges.subscribe(() => this.page.set(1));
  }

  protected toggleSort(key: 'number' | 'date' | 'quantity'): void {
    this.sort.set(this.sort() === key ? `-${key}` : key);
    this.page.set(1);
  }
  protected arrow(key: string): string { return this.sort() === key ? '▲' : this.sort() === `-${key}` ? '▼' : ''; }

  protected submit(m: Manifest): void { this.run(this.api.submitManifest(m.id)); }
  protected approve(m: Manifest): void { this.run(this.api.approveManifest(m.id)); }
  protected remove(m: Manifest): void { if (confirm(`Delete draft ${m.manifestNumber}?`)) this.run(this.api.deleteManifest(m.id)); }
  protected startReject(m: Manifest): void { this.rejectNote.set(''); this.rejecting.set(m); }
  protected confirmReject(): void {
    const m = this.rejecting();
    if (!m) return;
    this.run(this.api.rejectManifest(m.id, this.rejectNote().trim()));
    this.rejecting.set(null);
  }

  private run(action: Observable<unknown>): void {
    this.actionError.set('');
    action.subscribe({ next: () => this.reload.next(), error: (e: unknown) => { this.actionError.set(problemMessage(e)); this.reload.next(); } });
  }
}

export type { ManifestStatus };
