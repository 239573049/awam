[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$NoBuild,
    [int]$PdhAllocBudgetBytes = 512,
    [double]$NativeAllocBudgetBytesPerProcess = 200,
    [double]$PdhTimeBudgetMs = 12.0,
    [double]$NativeTimeBudgetMs = 60.0
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $NoBuild) {
    & dotnet build (Join-Path $root 'tools\Awam.Bench\Awam.Bench.csproj') -c $Configuration -v quiet | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Bench build failed (exit $LASTEXITCODE)." }
}

$exe = Join-Path $root "tools\Awam.Bench\bin\$Configuration\net10.0-windows\Awam.Bench.exe"
if (-not (Test-Path $exe)) { throw "Bench executable not found: $exe" }

$output = & $exe profile 2>&1 | Out-String
$artifactDir = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force $artifactDir | Out-Null
Set-Content -Path (Join-Path $artifactDir 'bench-profile-gate.txt') -Value $output -Encoding UTF8
Write-Host $output.Trim()

$inv = [System.Globalization.CultureInfo]::InvariantCulture
if ($output -notmatch 'PDH\.Sample alternating GPU/core x\d+: ([0-9.]+) ms/sample, (\d+) B/sample allocated') {
    throw 'Unable to parse PDH profile line from Awam.Bench output.'
}
$pdhMs = [double]::Parse($Matches[1], $inv)
$pdhBytes = [int]$Matches[2]

if ($output -notmatch 'WindowsSystemSampler\.Sample x\d+ \(250 ms apart\): ([0-9.]+) ms/sample, ([0-9,]+) B/sample allocated, avg-processes=(\d+)') {
    throw 'Unable to parse native sampler profile line from Awam.Bench output.'
}
$nativeMs = [double]::Parse($Matches[1], $inv)
$nativeBytes = [int]($Matches[2] -replace ',', '')
$processes = [int]$Matches[3]
$bytesPerProcess = [Math]::Round($nativeBytes / [Math]::Max(1, $processes), 1)

$failures = New-Object System.Collections.Generic.List[string]
if ($pdhBytes -gt $PdhAllocBudgetBytes) { $failures.Add("PDH allocation $pdhBytes B/sample exceeds budget $PdhAllocBudgetBytes B/sample.") }
if ($bytesPerProcess -gt $NativeAllocBudgetBytesPerProcess) { $failures.Add("Native sampler allocation $bytesPerProcess B/process exceeds budget $NativeAllocBudgetBytesPerProcess B/process.") }
if ($pdhMs -gt $PdhTimeBudgetMs) { $failures.Add("PDH sample time $pdhMs ms exceeds loose time budget $PdhTimeBudgetMs ms.") }
if ($nativeMs -gt $NativeTimeBudgetMs) { $failures.Add("Native sampler time $nativeMs ms exceeds loose time budget $NativeTimeBudgetMs ms.") }

Write-Host ("Perf gate: PDH {0:0.00} ms / {1} B per sample (budget {2:0.0} ms / {3} B); native {4:0.00} ms / {5:0.0} B per process, {6} processes (budget {7:0.0} ms / {8:0.0} B)" -f `
    $pdhMs, $pdhBytes, $PdhTimeBudgetMs, $PdhAllocBudgetBytes, $nativeMs, $bytesPerProcess, $processes, $NativeTimeBudgetMs, $NativeAllocBudgetBytesPerProcess)

if ($failures.Count -gt 0) {
    foreach ($failure in $failures) { Write-Host "FAIL: $failure" -ForegroundColor Red }
    exit 1
}
Write-Host 'Perf gate PASSED.' -ForegroundColor Green
exit 0
