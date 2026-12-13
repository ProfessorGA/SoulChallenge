[CmdletBinding()]
param([switch] $Docker)
. (Join-Path $PSScriptRoot 'common.ps1')
Push-Location $RepoRoot
try {
    Assert-SoulTools -Docker:$Docker
    Invoke-ProjectCommand { dotnet restore backend/SoulChallenge.sln --locked-mode }
    Invoke-ProjectCommand { dotnet publish backend/src/SoulChallenge.API -c Release --no-restore }
    Push-Location frontend
    try {
        Invoke-ProjectCommand { npm.cmd ci }
        Invoke-ProjectCommand { npm.cmd run build }
    } finally { Pop-Location }
    if ($Docker) { Invoke-ProjectCommand { docker build -f backend/Dockerfile -t soulchallenge-api:local . } }
} finally { Pop-Location }
