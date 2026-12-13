# Production deployment

Use the existing [GitHub repository](https://github.com/ProfessorGA/SoulChallenge) and existing Neon, Render, and Vercel accounts. Repository visibility and provider plans are account settings. Verify free-tier eligibility for the intended use before enabling production.

## GitHub

Run local verification first and push via the authorized account.

```powershell
git remote -v
git status --short --branch
git push -u origin main
```

Use **Soul Challenge CI / Build and verify** as a required check where supported. It runs PostgreSQL integration and browser tests, audits dependencies, builds the Docker image and scans Git history for secrets.

## Neon

1. In the existing project or an isolated permitted project branch, create database `soulchallenge`. Create a migration role that owns the database and a separate least-privilege runtime role. Keep generated credentials in the provider secret store.
2. Copy a direct Neon endpoint for migration and a pooler endpoint for the runtime. In Npgsql set `Host`, `Database=soulchallenge`, `Username`, `Password`, `SSL Mode=VerifyFull`, and `Maximum Pool Size=12`. Do not add a certificate-trust bypass. [Neon connection pooling](https://neon.com/docs/connect/connection-pooling) · [Npgsql TLS settings](https://www.npgsql.org/doc/security.html)
3. Run a reviewed one-off migration using the direct connection. The initializer applies migrations, seeds questions and provisions the initial administrator. Use the runtime role for the service.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:Application__FrontendBaseUrl = Read-Host 'Exact HTTPS Vercel frontend origin'
$env:Cors__AllowedOrigins__0 = $env:Application__FrontendBaseUrl
$env:ConnectionStrings__DefaultConnection = Read-Host 'Direct Neon Npgsql connection string'
$env:Jwt__SigningKey = [Net.NetworkCredential]::new('', (Read-Host -AsSecureString 'Production signing key')).Password
$env:ADMIN_INITIAL_USERNAME = 'Alens227'
$env:ADMIN_INITIAL_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host -AsSecureString 'Strong initial administrator password')).Password
dotnet run --project backend/src/SoulChallenge.API -c Release --no-launch-profile -- --initialize
Remove-Item Env:ADMIN_INITIAL_PASSWORD
```

4. Using the migration role connected to `soulchallenge`, grant the runtime role database connect, schema usage, table CRUD and sequence usage. Alter default privileges for future tables owned by the migration role. Review these grants if you use a non-default schema.

```sql
GRANT CONNECT ON DATABASE soulchallenge TO soulchallenge_runtime;
GRANT USAGE ON SCHEMA public TO soulchallenge_runtime;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO soulchallenge_runtime;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO soulchallenge_runtime;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO soulchallenge_runtime;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO soulchallenge_runtime;
```

## Render

Import [render.yaml](../render.yaml) from the authorized Git repository. Use repository root Docker context, `backend/Dockerfile`, one instance and `/health/ready`. Configure the pooled Neon runtime connection, the persisted signing key and exact Vercel origin using Render's environment settings. The API binds to Render's assigned port. First bootstrap and subsequent migrations are controlled one-off operations from an authorized host with the migration connection. [Render Blueprint specification](https://render.com/docs/blueprint-spec) · [Render WebSockets](https://render.com/docs/websocket)

Keep auto-deploy set to **After CI Checks Pass**. Render free instances can cold start or restart. Existing PostgreSQL state and reconnecting clients handle recovery. Review capacity and terms before public traffic. [Render deploy gates](https://render.com/docs/deploys) · [Render Free limits](https://render.com/docs/free)

## Vercel

The `soul-challenge` project is configured for root `frontend`, Angular, Node 24, install command `npm ci`, build command `npm run build` and output directory `dist/soul-challenge/browser`. Its production environment already sets `APP_ENVIRONMENT=production`. Once Render has a working HTTPS endpoint, set `API_BASE_URL` to that origin and `SIGNALR_HUB_URL` to that origin plus `/hubs/challenge`. Link the existing project to GitHub `ProfessorGA/SoulChallenge` on `main` once those values and the deployment gate are configured. The frontend build writes these public values to a runtime JSON file. [Soul Challenge Vercel project](https://vercel.com/alensaji82-1538s-projects/soul-challenge)

Use Vercel Deployment Checks when available. On plans without deployment checks, turn off production Git auto-deploy and promote only after the named GitHub workflow is green. Verify the actual resulting domains and update matching Render CORS settings. [Vercel SPA rewrites](https://vercel.com/kb/guide/why-is-my-deployed-project-giving-404) · [Vercel Deployment Checks](https://vercel.com/docs/deployment-checks)

Smoke test authorized administrator login, hard refresh on `/admin/dashboard`, an isolated invitation, WebSocket connection and a server-authorized reveal. Validate HTTPS, database TLS, expected CSP, provider log retention, backup handling and the real privacy contact before launch.
