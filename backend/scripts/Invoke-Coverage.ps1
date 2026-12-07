<#
.SYNOPSIS
    Runs ThemeTrail backend tests with code coverage and builds a report.

.DESCRIPTION
    Executes unit and integration tests (integration tests need Docker for
    Testcontainers), collects Cobertura coverage with coverlet using
    backend/coverage.runsettings, merges the results with ReportGenerator
    and optionally fails when line coverage is below a threshold.

.PARAMETER MinimumLineCoverage
    Minimum line coverage in percent. The script exits with code 1 below it.

.PARAMETER UnitOnly
    Run only the unit test project (no Docker required).

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/Invoke-Coverage.ps1 -MinimumLineCoverage 70
#>
param(
    [int]$MinimumLineCoverage = 0,
    [switch]$UnitOnly
)

$ErrorActionPreference = 'Stop'
$backend = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent $backend
$results = Join-Path $backend 'TestResults'
$report = Join-Path $results 'coverage-report'
$settings = Join-Path $backend 'coverage.runsettings'

if (Test-Path $results) { Remove-Item $results -Recurse -Force }

$target = Join-Path $backend 'ThemeTrail.slnx'
if ($UnitOnly) {
    $target = Join-Path $backend 'tests/ThemeTrail.Api.UnitTests/ThemeTrail.Api.UnitTests.csproj'
}

Push-Location $repoRoot
try {
    dotnet tool restore | Out-Null

    dotnet test $target --settings $settings --collect:'XPlat Code Coverage' --results-directory $results
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    $files = Get-ChildItem $results -Recurse -Filter 'coverage.cobertura.xml'
    if (-not $files) { throw 'No coverage files were produced.' }
    $reports = ($files | ForEach-Object { $_.FullName }) -join ';'

    dotnet tool run reportgenerator "-reports:$reports" "-targetdir:$report" '-reporttypes:Html;TextSummary;Cobertura;MarkdownSummaryGithub'
    if ($LASTEXITCODE -ne 0) { throw 'Report generation failed.' }
}
finally {
    Pop-Location
}

$summary = Get-Content (Join-Path $report 'Summary.txt') -Encoding UTF8
$summary | Select-Object -First 16

[xml]$merged = Get-Content (Join-Path $report 'Cobertura.xml')
$lineRate = [math]::Round([double]$merged.coverage.'line-rate' * 100, 1)
Write-Host ("Line coverage: {0}% (minimum {1}%)" -f $lineRate, $MinimumLineCoverage)
Write-Host ("HTML report: {0}" -f (Join-Path $report 'index.html'))

if ($lineRate -lt $MinimumLineCoverage) {
    Write-Host 'Coverage gate FAILED.' -ForegroundColor Red
    exit 1
}
exit 0
