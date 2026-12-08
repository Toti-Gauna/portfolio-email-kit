# Security notes

What is in place, and where to look.

| Concern | Measure | Where |
|---|---|---|
| Authentication | JWT bearer. Entra ID (OIDC) in production; locally signed tokens only in Development. Dev mode throws at startup elsewhere unless explicitly allowed. | `Auth/AuthSetup.cs` |
| Authorization | Fallback policy requires a signed-in user on every endpoint; `ManagerOrAbove` and `AdminOnly` policies on writes. | `Auth/AuthSetup.cs`, controllers |
| Tenant isolation | Global query filters, `SaveChanges` guard, facility ownership checks, tenant read from the token. | `Data/EcoTrackDbContext.cs`, `Tenancy/` |
| Injection | EF Core parameterized queries only; no raw SQL. | everywhere |
| Input validation | Server-side validation of every field and every CSV row; 2 MB and 5,000-row limits on imports. | `Features/Manifests`, `Features/Imports` |
| Abuse | Rate limiting: global per user, tight on sign-in, tight on imports and report generation. | `Program.cs` |
| Browser hardening | `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy` and a strict `Content-Security-Policy` on API responses; CORS limited to configured origins. | `Infrastructure/Http.cs` |
| Error leakage | Global handler returns RFC 7807 problem details with no stack traces. | `Infrastructure/Http.cs` |
| Auditability | Every state change writes an audit entry (who, what, when). | `Features/Common.cs` |
| Secrets | Read from configuration / environment / Key Vault. The repo holds only placeholders and a dev-only signing key. | `appsettings*.json` |
| AI risks | Data is passed inside `<data>` tags and treated as untrusted; output must cite supplied manifests or it is dropped; a human approves. | `Features/Reports` |

## Not done yet (be honest about it)

- No real Entra tenant was used to test token validation.
- Token storage in the SPA is `sessionStorage` for the demo; production should use MSAL with its own storage and refresh handling.
- No dependency scanning or secret scanning is configured beyond what GitHub offers by default; enable Dependabot and secret scanning on the repository.
- No penetration test.
