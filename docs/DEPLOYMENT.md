# Production deployment

## V3 rollout

Apply both additive V3 migrations and run the idempotent initializer with the existing direct Neon migration role. Confirm the 300 V3 version-one rows and the retained V1/V2 banks before the application release. The prior V2 backend filters its question reads by bank. After GitHub checks pass, wait for the matching Render deployment before promoting the staged Vercel frontend. Verify the new release with a synthetic V3 session, both report languages, and a temporary reveal.

Use the existing [GitHub repository](https://github.com/ProfessorGA/SoulChallenge) and existing Neon, Render, and Vercel accounts. Repository visibility and provider plans are account settings. Verify free-tier eligibility for the intended use before enabling production.

## Live production

- Participants can start from the [Soul Challenge homepage](https://soul-challenge.vercel.app/#start). Use [administrator sign-in](https://soul-challenge.vercel.app/admin/login) to issue invitations.
- The API runs on Render Free in Singapore and uses the isolated Neon PostgreSQL 17 `soulchallenge` project in Singapore. [Render API readiness](https://soul-challenge-api.onrender.com/health/ready)
- The quick reflection release `456d235` is live on Render and Vercel. A production mobile test verified all 15 answers, the immediate participant summary, refresh recovery and the administrator report. The synthetic challenge was removed. [GitHub Actions verification](https://github.com/ProfessorGA/SoulChallenge/actions/runs/49140257160)
- The initial administrator is `Alens227`. Its generated password is stored in a Windows user-encrypted file outside the repository on the provisioning workstation. The Render service uses the database runtime role. External AI starts disabled.

## GitHub

Run local verification first and push via the authorized account.

```powershell
git remote -v
git status --short --branch
git push -u origin main
```

Use **Soul Challenge CI / Build and verify** as a required check where supported. It runs PostgreSQL integration and browser tests, audits dependencies, builds the Docker image and scans Git history for secrets.

## Neon

### Upgrade the running V1 service to V2

1. Verify the Neon restore window and the isolated database name. Apply only the additive migration while the original API is live. Run the EF tool with the direct, TLS-verified migration connection in `ConnectionStrings__DefaultConnection`.
2. Verify the runtime role can access `SelectionHistory`. Deploy the V2 API after its GitHub workflow passes and confirm Render reports the intended commit as live.
3. Execute the initializer under the migration role to import and verify all 150 V2 definitions. The original API reads all active questions, so publish the V2 seed only after that API has been replaced.
4. Promote the verified frontend build, verify the authenticated V2 bank and complete a synthetic session. During recovery, keep the additive schema and data in place. A backend rollback must still understand both banks once V2 sessions exist.

```powershell
dotnet ef database update 20261213095930_AddVersionedV2QuestionBank --project backend/src/SoulChallenge.Infrastructure --startup-project backend/src/SoulChallenge.API --configuration Release
```

### First provision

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

Production auto-deploy is set to **After CI Checks Pass** for backend, question seed and Docker context changes. Render free instances can cold start or restart. Existing PostgreSQL state and reconnecting clients handle recovery. Render's edge can challenge non-browser readiness probes. Verify browser availability and service deployment state when investigating an edge challenge. [Render deploy gates](https://render.com/docs/deploys) · [Render Free limits](https://render.com/docs/free) · [Render DDoS protection](https://render.com/docs/ddos-protection)

## Vercel

The GitHub-linked `soul-challenge` project uses `main`, root `frontend`, Angular, Node 24, install command `npm ci`, build command `npm run build`, and output directory `dist/soul-challenge/browser`. Production `API_BASE_URL` is `https://soul-challenge-api.onrender.com` and `SIGNALR_HUB_URL` appends `/hubs/challenge`. The frontend build writes these public values and `APP_ENVIRONMENT=production` to runtime configuration. [Soul Challenge Vercel project](https://vercel.com/alensaji82-1538s-projects/soul-challenge)

Automatic production domain assignment is disabled. For each release, confirm the GitHub workflow is green and the staged deployment is ready, then promote that deployment from the dashboard or with `vercel promote`. Validate the public domain and run the production smoke checks after promotion. [Vercel staged production deployments](https://vercel.com/changelog/stage-and-manually-promote-deployments-to-production) · [Vercel SPA rewrites](https://vercel.com/kb/guide/why-is-my-deployed-project-giving-404)

Smoke test authorized administrator login, hard refresh on `/admin/dashboard`, an isolated invitation, WebSocket connection and a server-authorized reveal. Validate HTTPS, database TLS, expected CSP, provider log retention, backup handling and the real privacy contact before launch.
