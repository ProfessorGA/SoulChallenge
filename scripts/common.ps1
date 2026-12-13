$ErrorActionPreference = 'Stop'
$script:RepoRoot = Split-Path $PSScriptRoot -Parent

function Invoke-ProjectCommand([scriptblock] $Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "Command exited with code $LASTEXITCODE." }
}

function Get-SoulSecret([int] $Length) {
    $bytes = New-Object byte[] $Length
    $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }
    return -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

function Get-SoulEnvironment {
    $values = @{}
    $path = Join-Path $RepoRoot '.env'
    if (!(Test-Path -LiteralPath $path)) { throw 'Run scripts/setup.ps1 to create your local .env.' }
    foreach ($line in Get-Content -LiteralPath $path) {
        if ($line -match '^([A-Za-z][A-Za-z0-9_]*)=(.*)$') { $values[$Matches[1]] = $Matches[2] }
    }
    return $values
}

function Assert-SoulTools([switch] $Docker) {
    foreach ($name in @('dotnet', 'node', 'npm.cmd', 'git')) {
        if (!(Get-Command $name -ErrorAction SilentlyContinue)) { throw "Install $name using the README instructions." }
    }
    if ((node --version) -notmatch '^v24\.') { throw 'Use Node 24.x for this project.' }
    if (!(dotnet --list-sdks | Where-Object { $_ -match '^10\.' })) { throw 'Install the .NET 10 SDK.' }
    if ($Docker) {
        if (!(Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Install Docker Desktop or follow the native PostgreSQL instructions in README.md.' }
        Invoke-ProjectCommand { docker compose version }
    }
}
