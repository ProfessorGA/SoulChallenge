[CmdletBinding()]
param([switch] $SkipBrowser)
. (Join-Path $PSScriptRoot 'common.ps1')
Push-Location $RepoRoot
try {
    Assert-SoulTools
    if (!$env:SOUL_TEST_CONNECTION) {
        Assert-SoulTools -Docker
        $local = Get-SoulEnvironment
        Invoke-ProjectCommand { docker compose up -d --wait postgres }
        $password = $local['POSTGRES_PASSWORD']
        $env:SOUL_TEST_CONNECTION = "Host=localhost;Port=5432;Database=soulchallenge_test;Username=soulchallenge;Password=$password;SSL Mode=Disable"
    }
    Invoke-ProjectCommand { dotnet restore backend/SoulChallenge.sln --locked-mode }
    Invoke-ProjectCommand { dotnet test backend/SoulChallenge.sln -c Release --no-restore }
    Push-Location frontend
    try {
        Invoke-ProjectCommand { npm.cmd ci }
        Invoke-ProjectCommand { npm.cmd test }
        if (!$SkipBrowser) {
            if (!$env:SOULE2E_PASSWORD -or $env:SOULE2E_ISOLATED -ne '1') {
                throw 'Set the isolated browser test services and credentials as described in docs/TESTING.md, or pass -SkipBrowser.'
            }
            Invoke-ProjectCommand { node node_modules/@playwright/test/cli.js install chromium }
            Invoke-ProjectCommand { npm.cmd run e2e }
        }
    } finally { Pop-Location }
} finally { Pop-Location }
