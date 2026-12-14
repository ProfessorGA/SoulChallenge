# Testing

Run `python scripts/validate-v3-bank.py` to validate the 300 V3 items and bilingual options. The .NET suite simulates 1,000 V3 paths, tests timing and immutable approvals against PostgreSQL, and checks font embedding in the Malayalam PDF. Playwright covers switching while an answer is selected, 30 positions, preview pause and resume, PDF downloads, and a 60-second server-authorized reveal.

## Local unit and integration tests

Set `SOUL_TEST_CONNECTION` to an isolated PostgreSQL database with “test” in its name. The fixture applies and exercises real EF migrations and uses synthetic records. It deletes the fixture challenges and administrator when finished.

```powershell
$env:SOUL_TEST_CONNECTION = Read-Host 'Isolated PostgreSQL test connection'
dotnet restore backend/SoulChallenge.sln --locked-mode
dotnet test backend/SoulChallenge.sln -c Release --no-restore
cd frontend
npm.cmd ci
npm.cmd test
npm.cmd run build
```

Integration tests exercise authorization, account and session rotation, invite replay, session isolation, consent, withdrawal, parallel answers, deadline expiry, restart recovery, optional AI fallback, response and note storage, private PDFs, report approval, grants, revocation, expiry and cascading deletion. The fixture uses a controllable clock for expiry assertions.

The migration test starts on the initial V1 schema, inserts a V1 answer and approved report, and checks both after applying V2 and seeding twice. The integration suite checks all 150 imported definitions through bootstrap validation and drives concurrent sessions through an intentional final-set collision.

The sampler test ran 1,000 synthetic paths, including all-skip and all-timeout runs. It measured 1,000 distinct sets and 1,000 distinct sequences, with a maximum overlap of 14 of 15 questions and zero simulated final-set fallbacks. It also verified that changing a response can change a later eligible selection.

## Local Playwright

Provision a separate synthetic application database using `--initialize` and start its API and Angular app. Pass the URLs if using ports other than 5000 and 4200. Configure both the API's frontend origin and Angular public config for those QA URLs.

```powershell
$env:SOULE2E_ISOLATED = '1'
$env:SOULE2E_USERNAME = 'Alens227'
$env:SOULE2E_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host -AsSecureString 'QA administrator password')).Password
$env:SOULE2E_API = 'http://localhost:5000'
$env:SOULE2E_FRONTEND = 'http://localhost:4200'
cd frontend
npx playwright install chromium
npm.cmd run e2e
```

The suite uses separate browser contexts for administrator and participant. It covers the standard 15-position workflow, presence, refresh, consent selection, opt-out and revocation, reconnection, manual notes, PDF download, expiry and revocation, deletion requests and mobile direct routing. Optional links and browser data are kept inside the isolated QA environment.

## Audits and deployment checks

```powershell
dotnet list backend/SoulChallenge.sln package --vulnerable --include-transitive
git diff --check
cd frontend
npm.cmd audit --omit=dev
npm.cmd audit --audit-level=high
```

The CI workflow also runs Gitleaks and builds the Linux container. Validate Windows and mobile layouts against the actual production domain before opening public traffic. Read [implementation progress](IMPLEMENTATION_PROGRESS.md) for the latest verification outcomes.
