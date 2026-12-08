# EcoTrack

Multi-tenant SaaS for **waste manifest tracking and environmental compliance reporting**. Companies that move regulated waste (used oil, batteries, solvents, medical waste...) record every shipment, send it for review, and produce compliance reports. Each company only ever sees its own data.

**Stack:** ASP.NET Core 8 · EF Core 8 (SQL Server) · Angular 22 (standalone, signals, RxJS) · Microsoft Entra ID (OAuth 2.0 / OIDC) · Azure · GitHub Actions · optional Claude API for report drafting.

## What it does

| Area | Details |
|---|---|
| Manifests | Create, edit, submit, approve, reject, delete. Draft → Submitted → Approved / Rejected. Filters, sorting, paging, optimistic concurrency. |
| Roles | `Viewer` reads, `Manager` creates and submits, `Admin` approves, rejects, deletes and approves reports. Enforced in the API and mirrored in the UI. |
| Multi-tenancy | One database, every row carries a `TenantId`. Isolation is enforced in three places (see below) and covered by tests. |
| CSV import (ETL) | Upload, **dry run** shows every bad row with reasons, then a transactional import. Duplicates, unknown facilities, bad dates and quantities are rejected row by row. |
| SLA job | Background service flags manifests that wait more than 7 days for review. |
| Dashboard | Totals, hazardous share, monthly chart, status and waste-type breakdowns, top facilities. |
| AI reports | Drafts a compliance report from the data. Every finding must cite real manifests, or it is dropped. A person (Admin) approves it. See [docs/AI-WORKFLOW.md](docs/AI-WORKFLOW.md). |
| Audit log | Who did what to which record, with timestamps. |

## Architecture

```mermaid
flowchart LR
  B[Angular SPA] -->|Bearer JWT| A[ASP.NET Core API]
  A -->|EF Core + tenant filter| D[(SQL Server)]
  A --> J[SLA background job]
  A -.->|optional| C[Claude Messages API]
  B -.->|sign-in| E[Microsoft Entra ID]
  A -.->|validates tokens| E
```

Tenant isolation, three layers:
1. **Query filter** on every tenant-owned entity, so a forgotten `Where` cannot leak data.
2. **`SaveChanges` guard**: writing a row of another tenant, or changing a row's `TenantId`, throws.
3. **API checks**: a facility id from another tenant is rejected as invalid input.

The tenant comes from the token (Entra `tid` claim mapped to a `Tenant` row), never from a request field.

## Run it locally (about 2 minutes)

Needs .NET 8 SDK and Node 22. No database to install: development mode uses SQLite with demo data for two fictional companies.

```bash
# terminal 1: API on http://localhost:5080  (Swagger at /swagger)
cd src/EcoTrack.Api && dotnet run

# terminal 2: web on http://localhost:4200
cd web && npm ci && npx ng serve
```

Sign in by picking a company and a role. Try importing `samples/manifests-demo-verde.csv` as *Verde Servicios Ambientales*: 5 rows are valid and 5 are rejected on purpose (unknown facility, unknown waste type, negative quantity, missing carrier + impossible date, duplicate number).

## Tests

```bash
dotnet test                    # 68 tests: unit + integration (tenant isolation, authorization, workflow, import, reports, SLA job)
cd web && npx ng test --watch=false   # 17 tests: auth/interceptor, error messages, role-based UI, form validation
```

CI (`.github/workflows/ecotrack-ci.yml`) runs both, then builds the Docker images.

## Configuration

| Setting | Meaning |
|---|---|
| `Auth:Mode` | `Entra` (default) or `Dev`. `Dev` is refused outside Development. |
| `Auth:Authority`, `Auth:Audience` | Entra ID v2 issuer and API app id. |
| `ConnectionStrings:Default`, `Database:Provider` | `SqlServer` (default) or `Sqlite` (local demo). |
| `Anthropic:ApiKey`, `Anthropic:Model` | Enables Claude for report drafting. Without a key, a rule-based writer is used. |
| `Reports:MinRecords` | Below this many manifests no report is drafted (default 5). |
| `Seed:Demo` | Loads demo data. Never enable in production. |

Secrets go in environment variables or Azure Key Vault, never in the repo.

## Design decisions

- **Optimistic concurrency** with a `Version` number so two people editing the same manifest cannot silently overwrite each other (the API answers 409 and the UI offers to reload).
- **Dry run first** for imports, because compliance data should never be half-loaded by surprise.
- **The model never gets the last word.** Its output is validated against the real data and approved by a person.
- **Simple over clever:** controllers, EF Core, no extra layers. The domain is small; the risk is in tenancy and data quality, so that is where the tests are.

## Honest limits

- **Microsoft Entra ID mode is implemented but not tested against a real tenant.** The Dev mode and all tests exercise the same authorization code path with locally signed tokens. Follow [docs/DEPLOY.md](docs/DEPLOY.md) to verify it with a real app registration.
- **SQL Server and the Docker images were not run** in the environment where this was built (no SQL Server instance and no Docker daemon available). Tests and the demo run on SQLite. The initial migration targets SQL Server; EF Core is the same code on both.
- **Nothing has been deployed to Azure.** The deploy workflow is a template.
- The Claude-backed report writer needs an API key and was tested with fakes, not live calls.
- No measured performance numbers: see [docs/SQL-PERFORMANCE.md](docs/SQL-PERFORMANCE.md) for the indexes and how to measure.

More: [Security](docs/SECURITY.md) · [AI workflow](docs/AI-WORKFLOW.md) · [SQL performance](docs/SQL-PERFORMANCE.md) · [Deploy](docs/DEPLOY.md)
