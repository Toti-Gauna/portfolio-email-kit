# EcoTrack: working agreement for AI agents

Multi-tenant waste-manifest SaaS. ASP.NET Core 8 API (`src/EcoTrack.Api`), xUnit tests (`tests/EcoTrack.Tests`), Angular 22 SPA (`web`).

## Commands
- API: `cd src/EcoTrack.Api && dotnet run` (http://localhost:5080, SQLite + demo data)
- API tests: `dotnet test` from this folder (must stay green; builds use `-warnaserror` in CI)
- Web: `cd web && npx ng serve` (proxies `/api` to 5080); tests: `npx ng test --watch=false`; build: `npx ng build`

## Rules that must not be broken
1. **Tenant isolation.** Every tenant-owned entity has `TenantId` and a global query filter. Never use `IgnoreQueryFilters()` outside tests and the SLA job. Never take a tenant id from a request body.
2. **Authorization.** Every endpoint requires auth by default. Writes need `ManagerOrAbove`; approve/reject/delete need `AdminOnly`. The UI hides what a role cannot do, but the API is the real check.
3. **AI output is never trusted.** Reports go through `ReportValidator` (every finding cites supplied manifests), start as Draft, and need an Admin to approve.
4. **No secrets in the repo.** Keys come from configuration. `Auth:Mode=Dev` is for Development only.
5. **No raw SQL.** EF Core only.
6. **Concurrency.** Updates carry the `Version`; a mismatch is a 409.

## Style
- Controllers stay thin; shared rules live in `ManifestRules` and the validators so they can be unit tested.
- Angular: standalone components, signals for state, RxJS for async streams, reactive forms, functional guards/interceptors, `OnPush`-friendly (zoneless) code.
- Add or update tests with every behaviour change. Do not claim something works without running it.
