[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'common.ps1')
Push-Location $RepoRoot
try {
    $path = Join-Path $RepoRoot '.state/frontend.json'
    if (Test-Path -LiteralPath $path) {
        $saved = Get-Content $path -Raw | ConvertFrom-Json
        $process = Get-Process -Id $saved.id -ErrorAction SilentlyContinue
        if ($process -and $process.StartTime.ToUniversalTime().Ticks.ToString() -eq $saved.started) { Stop-Process -InputObject $process }
        Remove-Item -LiteralPath $path
    }
    Invoke-ProjectCommand { docker compose stop backend postgres }
} finally { Pop-Location }
