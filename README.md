# Soul Challenge 2.0.0

**Discover the person within.** Soul Challenge is a private reflection on character and relationship values. Participants can start from the homepage with a display name and consent, or join using an administrator’s invitation. An administrator can follow progress with participant-controlled live sharing, review deterministic findings, and open a time-limited participant view. The standard challenge contains 15 adaptive scenarios with 30 seconds per question.

[Open Soul Challenge](https://soul-challenge.vercel.app/) · [Administrator sign-in](https://soul-challenge.vercel.app/admin/login)

The application uses Angular 21, ASP.NET Core 10, Identity, EF Core, PostgreSQL, SignalR, Chart.js and PDFsharp/MigraDoc. External AI is optional and starts disabled.

The V2 bank contains [all 150 supplied questions and options](database/seed/questions.v2.json) across 15 topics. The standard session mixes six formats, closes with a reflection question, and supports a longer response window. Reports cite the choices behind each observation and show topic and format coverage. The questions are original and unvalidated, and different question sets are not statistically equivalent.

Existing challenges and reports retain the V1 bank and their saved responses. New invitations default to V2. The administrator can choose V1, browse either bank, preview a synthetic sequence and publish new question versions.

## Start on Windows

Use .NET 10, Node 24, Git and Docker Desktop with the Compose plugin. If any are missing, these Windows Package Manager commands perform installation with the permissions requested by each installer.

```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
winget install --id OpenJS.NodeJS.LTS -e --version 24.24.0
winget install --id Git.Git -e
winget install --id Docker.DockerDesktop -e
```

Verify that the installed Node version is 24.x. If Windows Package Manager does not list that 24.x build, use the official Windows installer for Node 24. Start Docker Desktop, then run from the repository root. [Node 24 downloads](https://nodejs.org/dist/latest-v24.x/)

```powershell
powershell -NoProfile -File scripts/setup.ps1
```

Open [the local frontend](http://localhost:4200) and use **Admin login**. The initial username is `Alens227`. Setup creates a random local administrator password and writes it under `ADMIN_INITIAL_PASSWORD` in the ignored `.env` file. Read it locally, sign in, and change it under **Security** if needed. Bootstrap provisions the account only on first creation of that username.

```powershell
powershell -NoProfile -File scripts/start-dev.ps1
powershell -NoProfile -File scripts/stop-dev.ps1
```

The API readiness check is [localhost:5000/health/ready](http://localhost:5000/health/ready). Stopping the app preserves the local Docker PostgreSQL volume.

### Use a native PostgreSQL installation

Create an isolated `soulchallenge` database and a dedicated local role that owns it. Run the following from the repository root. Supply the actual database connection in your terminal and keep the values in your own secret store.

```powershell
. ./scripts/common.ps1
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5000'
$env:ConnectionStrings__DefaultConnection = Read-Host 'Local PostgreSQL connection string'
$env:Jwt__SigningKey = Get-SoulSecret 48
$env:ADMIN_INITIAL_USERNAME = 'Alens227'
$env:ADMIN_INITIAL_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host -AsSecureString 'Initial administrator password')).Password
dotnet restore backend/SoulChallenge.sln --locked-mode
dotnet run --project backend/src/SoulChallenge.API --no-launch-profile -- --initialize
Remove-Item Env:ADMIN_INITIAL_PASSWORD
dotnet run --project backend/src/SoulChallenge.API --no-launch-profile
```

Use a strong initial password of 14 or more characters with upper and lower case letters, numbers, and a symbol. Store the signing key securely if you need existing administrator sessions and in-flight invitation exchanges to survive an API restart. Start Angular in another terminal.

```powershell
cd frontend
npm.cmd ci
npm.cmd run start
```

## Build and verify

```powershell
powershell -NoProfile -File scripts/build-production.ps1
powershell -NoProfile -File scripts/build-production.ps1 -Docker
powershell -NoProfile -File scripts/test-all.ps1 -SkipBrowser
```

Angular output is `frontend/dist/soul-challenge/browser`. See [testing](docs/TESTING.md) for isolated Playwright runs and [deployment](docs/DEPLOYMENT.md) for production environment variables, controlled migrations, and hosting configuration.

## Repository map

```text
frontend/
  public/assets/       Original emblem and geometric artwork
  src/app/
    core/              API, models, timer and SignalR
    features/
      public/          Landing, privacy, terms, help and sign-in
      participant/     Consent, adaptive assessment, completion and results
      admin/           Dashboard, invitations, library, review and settings
    shared/            Brand and charts
  e2e/                 Playwright workflow tests
  scripts/             Public runtime configuration
backend/
  SoulChallenge.sln
  src/
    SoulChallenge.Domain/
    SoulChallenge.Application/
    SoulChallenge.Infrastructure/  EF Core migrations and report rendering
    SoulChallenge.API/             HTTP endpoints, auth, hub and worker
  tests/
    SoulChallenge.UnitTests/
    SoulChallenge.IntegrationTests/
  Dockerfile
database/
  seed/                Original, versioned question seed and licensed PDF fonts
  scripts/             Migration and backup guidance
scripts/               Windows setup, start, stop, build and test
docs/                  Architecture, assessment, operations and test evidence
.github/workflows/     CI and security checks
docker-compose.yml
render.yaml
```

- [Architecture](docs/ARCHITECTURE.md), [database](docs/DATABASE.md), and [API](docs/API.md)
- [Assessment research](docs/ASSESSMENT_RESEARCH.md), [question engine](docs/QUESTION_ENGINE.md), and [analysis engine](docs/ANALYSIS_ENGINE.md)
- [Security](docs/SECURITY.md), [privacy](docs/PRIVACY.md), and [AI configuration](docs/AI_CONFIGURATION.md)
- [Deployment](docs/DEPLOYMENT.md), [implementation progress](docs/IMPLEMENTATION_PROGRESS.md), and [known limitations](docs/KNOWN_LIMITATIONS.md)
