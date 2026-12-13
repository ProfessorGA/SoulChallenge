[CmdletBinding()]
param([switch] $NoStart)
. (Join-Path $PSScriptRoot 'common.ps1')
Push-Location $RepoRoot
try {
    Assert-SoulTools -Docker
    if (!(Test-Path -LiteralPath '.env')) {
        @(
            "POSTGRES_PASSWORD=$(Get-SoulSecret 24)"
            'ADMIN_INITIAL_USERNAME=Alens227'
            "ADMIN_INITIAL_PASSWORD=Local!a1-$(Get-SoulSecret 20)"
            "Jwt__SigningKey=$(Get-SoulSecret 48)"
        ) | Set-Content -Encoding ascii -LiteralPath '.env'
        Write-Host 'Initial administrator credentials were written to the ignored .env file.'
    }
    Invoke-ProjectCommand { dotnet restore backend/SoulChallenge.sln --locked-mode }
    Push-Location frontend
    try { Invoke-ProjectCommand { npm.cmd ci } } finally { Pop-Location }
    Invoke-ProjectCommand { docker compose up -d --wait postgres }
    Invoke-ProjectCommand { docker compose build backend }
    Invoke-ProjectCommand { docker compose run --rm backend --initialize }
    if (!$NoStart) { & (Join-Path $PSScriptRoot 'start-dev.ps1') }
} finally { Pop-Location }
