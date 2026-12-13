[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'common.ps1')
Push-Location $RepoRoot
try {
    Assert-SoulTools -Docker
    $null = Get-SoulEnvironment
    $state = Join-Path $RepoRoot '.state'
    [IO.Directory]::CreateDirectory($state) | Out-Null
    $pidFile = Join-Path $state 'frontend.json'
    if (Test-Path -LiteralPath $pidFile) {
        $old = Get-Content $pidFile -Raw | ConvertFrom-Json
        $existing = Get-Process -Id $old.id -ErrorAction SilentlyContinue
        if ($existing -and $existing.StartTime.ToUniversalTime().Ticks.ToString() -eq $old.started) {
            Write-Host 'The Soul Challenge frontend is already running.'
            return
        }
    }
    Invoke-ProjectCommand { docker compose up -d backend }
    $frontend = Join-Path $RepoRoot 'frontend'
    Push-Location $frontend
    try { Invoke-ProjectCommand { node scripts/config.mjs } } finally { Pop-Location }
    $launch = @{
        FilePath = (Get-Command node).Source
        WorkingDirectory = $frontend
        ArgumentList = @('node_modules/@angular/cli/bin/ng.js', 'serve', '--host', 'localhost', '--port', '4200')
        WindowStyle = 'Hidden'
        RedirectStandardOutput = Join-Path $state 'frontend.out.log'
        RedirectStandardError = Join-Path $state 'frontend.err.log'
        PassThru = $true
    }
    $process = Start-Process @launch
    @{ id = $process.Id; started = $process.StartTime.ToUniversalTime().Ticks.ToString() } | ConvertTo-Json | Set-Content $pidFile
    Write-Host 'Frontend http://localhost:4200  Backend http://localhost:5000/health/ready'
} finally { Pop-Location }
