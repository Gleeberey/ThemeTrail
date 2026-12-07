<#
.SYNOPSIS
    Backend quality gate for ThemeTrail.

.DESCRIPTION
    Fails (exit code 1) when any of the following checks fails:
      1. Release build of the solution with warnings treated as errors.
      2. dotnet format --verify-no-changes (code style and whitespace).
      3. No known vulnerable NuGet packages (direct or transitive).
      4. Unit and integration tests pass (integration tests need Docker).
      5. Merged line and branch coverage are at or above the thresholds.
    The same script is used locally and in CI.

.PARAMETER MinimumLineCoverage
    Minimum merged line coverage in percent (default 80).

.PARAMETER MinimumBranchCoverage
    Minimum merged branch coverage in percent (default 80).

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/Invoke-QualityGate.ps1
#>
param(
    [int]$MinimumLineCoverage = 80,
    [int]$MinimumBranchCoverage = 80
)

$ErrorActionPreference = 'Stop'
$backend = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $backend 'ThemeTrail.slnx'
$failures = [System.Collections.Generic.List[string]]::new()

function Invoke-Step([string]$name, [scriptblock]$action) {
    Write-Host "==> $name" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -ne 0) {
        $failures.Add($name)
        Write-Host "FAILED: $name" -ForegroundColor Red
    }
}

Invoke-Step 'Build (Release, warnings as errors)' {
    dotnet build $solution -c Release -warnaserror --nologo
}

Invoke-Step 'Formatting (dotnet format)' {
    dotnet format $solution --verify-no-changes
}

Invoke-Step 'Vulnerable packages' {
    $output = dotnet list $solution package --vulnerable --include-transitive 2>&1 | Out-String
    Write-Host $output
    # Vulnerable packages are listed as lines starting with '>' in every locale.
    if ($output -match '(?im)^\s*>\s') { $global:LASTEXITCODE = 1 } else { $global:LASTEXITCODE = 0 }
}

Invoke-Step 'Tests and coverage' {
    & (Join-Path $PSScriptRoot 'Invoke-Coverage.ps1') -MinimumLineCoverage $MinimumLineCoverage
}

$cobertura = Join-Path $backend 'TestResults/coverage-report/Cobertura.xml'
if (Test-Path $cobertura) {
    [xml]$merged = Get-Content $cobertura
    $branchRate = [math]::Round([double]$merged.coverage.'branch-rate' * 100, 1)
    Write-Host ("Branch coverage: {0}% (minimum {1}%)" -f $branchRate, $MinimumBranchCoverage)
    if ($branchRate -lt $MinimumBranchCoverage) { $failures.Add('Branch coverage') }
}
else {
    $failures.Add('Coverage report missing')
}

if ($failures.Count -gt 0) {
    Write-Host ("Quality gate FAILED: {0}" -f ($failures -join ', ')) -ForegroundColor Red
    exit 1
}
Write-Host 'Quality gate PASSED.' -ForegroundColor Green
exit 0
