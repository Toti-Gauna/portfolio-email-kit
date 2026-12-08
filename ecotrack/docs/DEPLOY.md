# Deploying to Azure with Microsoft Entra ID

Nothing here has been run for this project; it is the checklist to do it and verify it.

## 1. Entra ID
1. Register an app for the **API** (App registrations → New). Set *Application ID URI* to `api://<client-id>`. Under *App roles* create `Viewer`, `Manager` and `Admin` (allowed member types: Users).
2. Register an app for the **SPA** with redirect URI of your web URL (platform *Single-page application*). Grant it the API's delegated permission.
3. Assign users to the roles in *Enterprise applications → Users and groups*.
4. In `appsettings` / App Service settings: `Auth__Mode=Entra`, `Auth__Authority=https://login.microsoftonline.com/<directory-id>/v2.0`, `Auth__Audience=api://<client-id>`.
5. Create a `Tenants` row per customer with `ExternalTenantId` = the customer's Entra `tid`. Users from unknown tenants get no data.
6. **Frontend:** replace `AuthService.login` with MSAL (`@azure/msal-angular`); the rest of the app only reads `token()` and `me()`.

## 2. Azure resources
- Azure SQL Database. Apply the migration: `dotnet ef database update --project src/EcoTrack.Api` (or set `Database__AutoMigrate=true` once).
- App Service (Linux, .NET 8) for the API with settings: `ConnectionStrings__Default`, `Auth__*`, `Cors__Origins__0=<web url>`, optionally `Anthropic__ApiKey` from Key Vault. Use managed identity to reach SQL where possible.
- Static Web App for the SPA (config in `web/public/staticwebapp.config.json`). The SPA calls `/api`, so either link the API as the Static Web App backend, or put both behind one domain with a reverse proxy.
- Application Insights for logs and the `/health` probe.

## 3. GitHub
- Create the GitHub *environment* `production` and add secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_STATIC_WEB_APPS_API_TOKEN`, and variables `ECOTRACK_API_APP`, `ECOTRACK_WEB_APP`.
- Configure a federated credential for the repo on an Azure app registration (OIDC) and give it Contributor on the resource group.
- Run **EcoTrack deploy (Azure)** from the Actions tab.

## 4. Verify
- `GET /health` is 200.
- Sign in with a Manager and an Admin user; confirm a Viewer cannot create or approve.
- Sign in as a user from a second customer tenant and confirm none of the first customer's data is visible.
