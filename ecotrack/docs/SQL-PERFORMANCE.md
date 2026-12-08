# SQL performance notes

No benchmark numbers are claimed here because none were measured against SQL Server. This describes the design and how to measure.

## Indexes (all lead with `TenantId`, because every query is tenant-filtered)

| Table | Index | Serves |
|---|---|---|
| WasteManifests | `(TenantId, ManifestNumber)` unique | duplicate check, search by number |
| WasteManifests | `(TenantId, Status, ManifestDate)` | list filtered by status, sorted by date; SLA job |
| WasteManifests | `(TenantId, FacilityId, ManifestDate)` | per-facility list and reports |
| Facilities | `(TenantId, Code)` unique | CSV import lookup |
| ImportBatches / AuditEntries / ReportDrafts | `(TenantId, CreatedAt)` or `(TenantId, At)` | history screens |

## Patterns used

- Paging with `Skip/Take` and a deterministic secondary sort so pages are stable.
- Dashboard aggregates are computed in the database (`GroupBy` translated to SQL), not in memory.
- CSV import loads existing manifest numbers for the file in one query instead of one query per row.
- Read-only list queries project to DTOs (no entity tracking of full rows).
- Report generation caps the records sent to the model (`Reports:MaxRecordsForModel`).

## How to measure

1. Run the stack with SQL Server (`docker compose up`), then load volume: import a generated CSV of 5,000 rows several times.
2. Turn on `Microsoft.EntityFrameworkCore.Database.Command` logging at `Information` to see the SQL.
3. In SSMS or Azure Data Studio run the slow query with *Include Actual Execution Plan* and check for index seeks (not scans) on `(TenantId, ...)`.
4. `SET STATISTICS IO ON` for logical reads before and after any index change.
5. Record the result here with the date, row counts and numbers.

## Known trade-offs

- `Contains` search on number or carrier cannot use an index (a leading wildcard). Fine at this scale; at millions of rows move to full-text search.
- Offset paging gets slower on very deep pages; keyset paging would fix it if that ever matters.
