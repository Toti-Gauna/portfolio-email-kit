import { DecimalPipe, PercentPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { problemMessage } from '../../core/errors';
import { Dashboard } from '../../core/models';

type State = { loading: true } | { loading: false; error: string } | { loading: false; data: Dashboard };

@Component({
  selector: 'app-dashboard',
  imports: [DecimalPipe, PercentPipe, RouterLink],
  template: `
    <div class="row between">
      <h1>Dashboard</h1>
      <label class="inline">Period
        <select (change)="months.set(+$any($event.target).value)">
          @for (m of [3, 6, 12]; track m) { <option [value]="m" [selected]="m === months()">Last {{ m }} months</option> }
        </select>
      </label>
    </div>

    @let s = state();
    @if (s.loading) { <p class="muted">Loading...</p> }
    @else if ('error' in s) { <p class="error" role="alert">{{ s.error }}</p> }
    @else if ('data' in s) {
      @let d = s.data;
      <section class="cards" aria-label="Key figures">
        <div class="card stat"><span class="label">Manifests</span><strong>{{ d.totalManifests | number }}</strong></div>
        <div class="card stat"><span class="label">Waste moved</span><strong>{{ d.totalKg | number: '1.0-0' }} kg</strong></div>
        <div class="card stat"><span class="label">Hazardous share</span><strong>{{ d.hazardousShare | percent: '1.0-0' }}</strong></div>
        <a class="card stat" [class.alert]="d.slaBreached > 0" routerLink="/manifests" [queryParams]="{ status: 'Submitted' }">
          <span class="label">Waiting too long for review</span><strong>{{ d.slaBreached }}</strong>
        </a>
      </section>

      <section class="card">
        <h2>Waste per month</h2>
        <svg class="chart" [attr.viewBox]="'0 0 ' + chartWidth() + ' 180'" role="img" [attr.aria-label]="'Bar chart of kilograms of waste per month'">
          @for (bar of bars(); track bar.month) {
            <g>
              <rect [attr.x]="bar.x" [attr.y]="150 - bar.h" [attr.width]="bar.w" [attr.height]="bar.h" rx="3" class="bar"><title>{{ bar.month }}: {{ bar.kg | number: '1.0-0' }} kg in {{ bar.count }} manifests</title></rect>
              <text [attr.x]="bar.x + bar.w / 2" y="170" text-anchor="middle" class="axis">{{ bar.month.slice(5) }}</text>
            </g>
          }
        </svg>
      </section>

      <div class="grid2">
        <section class="card">
          <h2>By status</h2>
          <ul class="bars">
            @for (row of d.byStatus; track row.status) {
              <li><span>{{ row.status }}</span><div class="track"><div class="fill" [class]="'st-' + row.status" [style.width.%]="pct(row.count, d.totalManifests)"></div></div><b>{{ row.count }}</b></li>
            }
          </ul>
        </section>
        <section class="card">
          <h2>Top waste types (kg)</h2>
          <ul class="bars">
            @for (row of d.byWasteType; track row.wasteType) {
              <li><span>{{ row.wasteType }}</span><div class="track"><div class="fill" [style.width.%]="pct(row.quantityKg, maxWaste())"></div></div><b>{{ row.quantityKg | number: '1.0-0' }}</b></li>
            }
          </ul>
        </section>
      </div>

      <section class="card">
        <h2>Busiest facilities</h2>
        <table>
          <thead><tr><th>Facility</th><th class="num">Manifests</th><th class="num">Waste (kg)</th></tr></thead>
          <tbody>@for (f of d.topFacilities; track f.facility) { <tr><td>{{ f.facility }}</td><td class="num">{{ f.count }}</td><td class="num">{{ f.quantityKg | number: '1.0-0' }}</td></tr> }</tbody>
        </table>
      </section>
    }
  `,
})
export class DashboardPage {
  private readonly api = inject(ApiService);
  protected readonly months = signal(6);

  protected readonly state = toSignal(
    toObservable(this.months).pipe(
      switchMap((m) => this.api.dashboard(m).pipe(
        map((data): State => ({ loading: false, data })),
        catchError((e) => of<State>({ loading: false, error: problemMessage(e) })),
        startWith<State>({ loading: true }),
      )),
    ),
    { initialValue: { loading: true } as State },
  );

  private readonly data = computed(() => { const s = this.state(); return 'data' in s ? s.data : null; });
  protected readonly maxWaste = computed(() => Math.max(1, ...(this.data()?.byWasteType.map((w) => w.quantityKg) ?? [1])));
  protected readonly chartWidth = computed(() => Math.max(300, (this.data()?.byMonth.length ?? 6) * 56));
  protected readonly bars = computed(() => {
    const rows = this.data()?.byMonth ?? [];
    const max = Math.max(1, ...rows.map((r) => r.quantityKg));
    return rows.map((r, i) => ({ month: r.month, kg: r.quantityKg, count: r.count, x: i * 56 + 8, w: 40, h: Math.round((r.quantityKg / max) * 140) }));
  });

  protected pct(value: number, total: number): number { return total > 0 ? Math.round((value / total) * 100) : 0; }
}
