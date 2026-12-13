# Database operations

From the repository root, create a reviewed migration script as follows.

```powershell
cd backend
dotnet tool restore
dotnet ef migrations script --idempotent --project src/SoulChallenge.Infrastructure --startup-project src/SoulChallenge.API -o ../.state/migrations.sql
```

Create `.state` if needed. The EF design-time factory reads an optional local connection string. Generating SQL does not require database access.

Apply initial migrations and seed data using the one-off `--initialize` command documented in [deployment](../../docs/DEPLOYMENT.md). Back up through a direct Neon connection with `pg_dump --format=custom`, store the archive securely, and restore to an isolated database to test recovery. Preserve deletion outcomes before making any restored copy accessible.
