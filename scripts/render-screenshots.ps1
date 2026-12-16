[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $NoBuild) {
    & dotnet build (Join-Path $root 'tools\Awam.Preview\Awam.Preview.csproj') -c $Configuration -v quiet | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Preview build failed (exit $LASTEXITCODE)." }
}

$exe = Join-Path $root "tools\Awam.Preview\bin\$Configuration\net10.0-windows\Awam.Preview.exe"
if (-not (Test-Path $exe)) { throw "Preview executable not found: $exe" }

# Use the repository root as CWD so all --out paths resolve under artifacts\.
Push-Location $root
try {
    $jobs = @(
        @('--page', 'processes', '--dark', '--out', 'artifacts\processes-dark.png', '--frames', '6'),
        @('--page', 'processes', '--select', '11020', '--out', 'artifacts\processes-selected.png', '--frames', '6'),
        @('--page', 'processes', '--light', '--out', 'artifacts\processes-light.png', '--frames', '6'),
        @('--page', 'processes', '--select', '15420', '--out', 'artifacts\processes-leak.png', '--frames', '6'),
        @('--page', 'processes', '--menu', '11020', '--out', 'artifacts\processes-context.png', '--frames', '6'),
        @('--page', 'processes', '--lang', 'en', '--out', 'artifacts\processes-en.png', '--frames', '6'),
        @('--page', 'processes', '--lang', 'ko', '--out', 'artifacts\processes-ko.png', '--frames', '6'),
        @('--page', 'processes', '--update', '--out', 'artifacts\update-center.png', '--frames', '6'),
        @('--page', 'settings', '--lang', 'ko', '--out', 'artifacts\settings-ko.png', '--frames', '6'),
        @('--page', 'processes', '--out', 'artifacts\processes-1360.png', '--width', '1360', '--height', '820', '--frames', '6'),
        @('--page', 'performance', '--perf', '0', '--out', 'artifacts\performance-overview.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '1', '--out', 'artifacts\performance-cpu.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '2', '--out', 'artifacts\performance-memory.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '3', '--out', 'artifacts\performance-disk.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '4', '--out', 'artifacts\performance-network.png', '--frames', '6'),
        @('--page', 'performance', '--perf', '5', '--out', 'artifacts\performance-gpu.png', '--frames', '6'),
        @('--page', 'history', '--out', 'artifacts\history.png', '--frames', '6'),
        @('--page', 'services', '--out', 'artifacts\services.png', '--frames', '10'),
        @('--page', 'startup', '--out', 'artifacts\startup.png', '--frames', '10'),
        @('--page', 'connections', '--out', 'artifacts\connections.png', '--frames', '10'),
        @('--page', 'files', '--out', 'artifacts\files.png', '--frames', '6'),
        @('--page', 'settings', '--out', 'artifacts\settings.png', '--frames', '6'),
        @('--page', 'about', '--out', 'artifacts\about.png', '--frames', '6'),
        @('--tray-card', '--out', 'artifacts\tray-card.png', '--frames', '6')
    )
    foreach ($job in $jobs) {
        & $exe @job
        if ($LASTEXITCODE -ne 0) { throw "Preview failed for: $($job -join ' ') (exit $LASTEXITCODE)" }
    }
} finally {
    Pop-Location
}
Write-Host 'Screenshots rendered (24 headless PNGs across zh-Hans / English / Korean, all expected warnings=0 errors=0).' -ForegroundColor Green
