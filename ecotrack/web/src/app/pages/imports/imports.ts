import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { BehaviorSubject, catchError, firstValueFrom, of, switchMap } from 'rxjs';
import { ApiService, downloadBlob } from '../../core/api.service';
import { problemMessage } from '../../core/errors';
import { ImportResult } from '../../core/models';

/** Two steps on purpose: a dry run shows every rejected row first, and only a clean second step writes to the database. */
@Component({
  selector: 'app-imports',
  imports: [DatePipe],
  template: `
    <h1>CSV import</h1>
    <p class="muted">Upload a manifests file. First check it without saving anything, then import it. The import is all or nothing for the valid rows.</p>

    <section class="card">
      <div class="row">
        <input type="file" accept=".csv,text/csv" (change)="pick($event)" aria-label="CSV file" />
        <button class="btn" type="button" (click)="downloadTemplate()">Download template</button>
      </div>
      <div class="row">
        <button class="btn" type="button" [disabled]="!file() || busy()" (click)="check()">1. Check file</button>
        <button class="btn primary" type="button" [disabled]="!canCommit() || busy()" (click)="commit()">2. Import {{ preview()?.validRows ?? 0 }} valid rows</button>
      </div>
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    </section>

    @if (preview(); as r) {
      <section class="card" aria-live="polite">
        <h2>{{ r.dryRun ? 'Check result' : 'Import result' }} · {{ r.fileName }}</h2>
        <p>
          {{ r.totalRows }} rows · <b>{{ r.validRows }} valid</b> · <b [class.error]="r.rejected.length > 0">{{ r.rejected.length }} rejected</b>
          @if (!r.dryRun) { · <b>{{ r.importedRows }} imported</b> }
        </p>
        @if (r.rejected.length) {
          <table>
            <thead><tr><th>Row</th><th>Manifest</th><th>Problems</th></tr></thead>
            <tbody>
              @for (row of r.rejected; track row.row) {
                <tr><td>{{ row.row }}</td><td>{{ row.manifestNumber ?? '—' }}</td><td><ul>@for (e of row.errors; track $index) { <li>{{ e }}</li> }</ul></td></tr>
              }
            </tbody>
          </table>
        }
      </section>
    }

    <section class="card">
      <h2>Previous imports</h2>
      <table>
        <thead><tr><th>File</th><th>When</th><th>By</th><th class="num">Rows</th><th class="num">Imported</th><th class="num">Rejected</th><th>Mode</th></tr></thead>
        <tbody>
          @for (b of history() ?? []; track b.id) {
            <tr><td>{{ b.fileName }}</td><td>{{ b.createdAt | date: 'yyyy-MM-dd HH:mm' }}</td><td>{{ b.createdBy }}</td><td class="num">{{ b.totalRows }}</td><td class="num">{{ b.importedRows }}</td><td class="num">{{ b.rejectedRows }}</td><td>{{ b.mode }}</td></tr>
          } @empty { <tr><td colspan="7" class="muted center">No imports yet.</td></tr> }
        </tbody>
      </table>
    </section>
  `,
})
export class ImportsPage {
  private readonly api = inject(ApiService);
  private readonly refresh = new BehaviorSubject<void>(undefined);

  protected readonly file = signal<File | null>(null);
  protected readonly preview = signal<ImportResult | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly history = toSignal(this.refresh.pipe(switchMap(() => this.api.importHistory().pipe(catchError(() => of([]))))));

  protected canCommit(): boolean { const p = this.preview(); return !!p && p.dryRun && p.validRows > 0 && !!this.file(); }

  protected pick(event: Event): void {
    this.file.set((event.target as HTMLInputElement).files?.[0] ?? null);
    this.preview.set(null); this.error.set('');
  }

  protected check(): Promise<void> { return this.send(true); }
  protected commit(): Promise<void> { return this.send(false); }

  private async send(dryRun: boolean): Promise<void> {
    const file = this.file();
    if (!file) return;
    this.busy.set(true); this.error.set('');
    try {
      this.preview.set(await firstValueFrom(this.api.importManifests(file, dryRun)));
      if (!dryRun) this.refresh.next();
    } catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }

  protected async downloadTemplate(): Promise<void> {
    try { downloadBlob(await firstValueFrom(this.api.importTemplate()), 'manifests-template.csv'); }
    catch (e) { this.error.set(problemMessage(e)); }
  }
}
