#requires -Version 7.0
[CmdletBinding()]
param(
    [switch] $SkipPull,
    [switch] $ApplyFormat,
    [switch] $IncludePublish,
    [switch] $IncludeWsl,
    [switch] $IncludeVisualRegression,
    [ValidateNotNullOrEmpty()][string] $WslDistribution = 'Ubuntu-24.04',
    [string] $WslRepositoryPath,
    # Retained for compatibility with existing invocations. Coverage is always enabled.
    [switch] $IncludeCoverage,
    [ValidateRange(95, 100)][double] $MinimumLineCoverage = 95,
    [ValidateRange(90, 100)][double] $MinimumBranchCoverage = 90,
    [switch] $IncludeFormat,
    [switch] $NoProgress,
    [ValidateSet('Debug', 'Release')][string] $Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($IncludeWsl -and -not $IsWindows) {
    throw '-IncludeWsl is a Windows host option. Run the native Linux validation directly instead.'
}
$root = Split-Path -Parent $PSScriptRoot
$logRoot = Join-Path $root ('artifacts/validation/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
Write-Host "Logs: $logRoot"
$solution = 'OverlayPDF.slnx'
$testProject = 'tests/OverlayPDF.Tests/OverlayPDF.Tests.csproj'
$steps = [System.Collections.Generic.List[object]]::new()
function Add-Step([string] $Name, [string] $Executable, [string[]] $Arguments) {
    $steps.Add(@{ Name = $Name; Executable = $Executable; Arguments = $Arguments })
}
if (-not $SkipPull) { Add-Step 'pull' 'git' @('pull', '--ff-only') }
Add-Step 'revision' 'git' @('rev-parse', 'HEAD')
Add-Step 'sdk' 'dotnet' @('--version')
Add-Step 'restore' 'dotnet' @('restore', $solution, '--force-evaluate', '-p:NuGetAudit=true', '-p:NuGetAuditMode=all', '-p:NuGetAuditLevel=low')
Add-Step 'audit' 'dotnet' @('list', $solution, 'package', '--vulnerable', '--include-transitive', '--no-restore')
if ($ApplyFormat) {
    Add-Step 'format-fix' 'dotnet' @('format', $solution, '--no-restore')
    Add-Step 'style-fix' 'dotnet' @('format', 'style', $solution, '--no-restore', '--severity', 'error')
    Add-Step 'analyzer-fix' 'dotnet' @('format', 'analyzers', $solution, '--no-restore', '--severity', 'error')
}
Add-Step 'format' 'dotnet' @('format', $solution, '--verify-no-changes', '--no-restore')
Add-Step 'build' 'dotnet' @('build', $solution, '-c', $Configuration, '--no-restore')
$testArguments = @('test', '--project', $testProject, '--configuration', $Configuration, '--no-build', '--no-restore', '--no-ansi', '--no-progress', '--results-directory', $logRoot, '--', '--show-test-results', 'failed', '--report-trx', '--report-trx-filename', 'tests.trx')
$testArguments += @('--coverage', '--coverage-output-format', 'cobertura',
    '--coverage-output', (Join-Path $logRoot 'coverage.cobertura.xml'),
    '--coverage-settings', (Join-Path $PSScriptRoot 'coverage.settings.xml'))
Add-Step 'test' 'dotnet' $testArguments
if ($IncludePublish) {
    Add-Step 'publish' 'dotnet' @('publish', 'src/OverlayPDF/OverlayPDF.csproj', '-c', $Configuration, '--no-restore', '-o', (Join-Path $logRoot 'publish'))
}
if ($IncludeVisualRegression) {
    $python = if ($IsWindows) { 'python' } else { 'python3' }
    Add-Step 'visual-harness' $python @('-m', 'unittest', 'discover', '-s', (Join-Path $PSScriptRoot 'visual-regression'), '-p', 'test_*.py', '-v')
    Add-Step 'visual-regression' $python @((Join-Path $PSScriptRoot 'visual-regression/verify.py'),
        '--configuration', $Configuration, '--output', (Join-Path $logRoot 'visual-regression'))
}
if ($IncludeWsl) {
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    $wslArguments = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'Invoke-WslTests.ps1'),
        '-Distribution', $WslDistribution, '-Configuration', $Configuration,
        '-MinimumLineCoverage', $MinimumLineCoverage.ToString($invariant),
        '-MinimumBranchCoverage', $MinimumBranchCoverage.ToString($invariant))
    if ($IncludeVisualRegression) { $wslArguments += '-IncludeVisualRegression' }
    if (-not [string]::IsNullOrWhiteSpace($WslRepositoryPath)) {
        $wslArguments += @('-RepositoryPath', $WslRepositoryPath)
    }
    Add-Step 'wsl' 'pwsh' $wslArguments
}
Add-Step 'diff' 'git' @('diff', '--check')
Add-Step 'staged-diff' 'git' @('diff', '--cached', '--check')
$failed = $false
$index = 0
Push-Location $root
try {
    foreach ($step in $steps) {
        $index++
        if ($failed) {
            Write-Host "[$index/$($steps.Count)] $($step.Name) NOT RUN"
            continue
        }
        $log = Join-Path $logRoot ($step.Name + '.log')
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $arguments = $step.Arguments
        try {
            & $step.Executable @arguments 2>&1 | ForEach-Object { "$_" } | Set-Content -Path $log
            $code = $LASTEXITCODE
            if ($step.Name -eq 'test' -and $code -eq 0) {
                $report = Join-Path $logRoot 'tests.trx'
                if (-not (Test-Path $report)) { throw 'Missing TRX report.' }
                [xml] $trx = Get-Content $report -Raw
                $counts = $trx.TestRun.ResultSummary.Counters
                if ([int] $counts.total -le 0 -or [int] $counts.executed -le 0 -or [int] $counts.failed -gt 0) {
                    throw 'Empty or failed test report.'
                }
                Write-Host "Tests: $($counts.total) total, $($counts.passed) passed, $($counts.failed) failed"
                $coverageFile = Join-Path $logRoot 'coverage.cobertura.xml'
                if (-not (Test-Path $coverageFile)) { throw 'Missing coverage report.' }
                [xml] $coverage = Get-Content $coverageFile -Raw
                $coverageRoot = $coverage.DocumentElement
                # A missing production assembly must not silently improve aggregate coverage.
                $expectedCoveragePackages = @('OverlayPDF', 'OverlayPDF.Domain', 'OverlayPDF.Application', 'OverlayPDF.Infrastructure')
                $coveredPackages = @($coverageRoot.packages.package | ForEach-Object { $_.name })
                foreach ($package in $expectedCoveragePackages) {
                    if ($package -notin $coveredPackages) { throw "Coverage report is missing production assembly '$package'." }
                }
                $validLines = [long] $coverageRoot.GetAttribute('lines-valid')
                if ($validLines -le 0) { throw 'Coverage report contains no coverable lines.' }
                $lineCoverage = 100.0 * [long] $coverageRoot.GetAttribute('lines-covered') / $validLines
                $validBranches = [long] $coverageRoot.GetAttribute('branches-valid')
                $branchCoverage = if ($validBranches -gt 0) {
                    100.0 * [long] $coverageRoot.GetAttribute('branches-covered') / $validBranches
                } else { $null }
                Write-Host ("Line coverage: {0:F2}%" -f $lineCoverage)
                if ($null -ne $branchCoverage) { Write-Host ("Branch coverage: {0:F2}%" -f $branchCoverage) }
                else { Write-Host 'Branch coverage: not reported by collector.' }
                Write-Host ("Required coverage: {0:F2}% lines, {1:F2}% branches" -f $MinimumLineCoverage, $MinimumBranchCoverage)
                if ($lineCoverage -lt $MinimumLineCoverage) { throw "Line coverage is below $MinimumLineCoverage%." }
                if ($null -eq $branchCoverage -or $branchCoverage -lt $MinimumBranchCoverage) {
                    throw "Branch coverage is unavailable or below $MinimumBranchCoverage%."
                }
            }
            if ($step.Name -eq 'audit' -and (Select-String -Path $log -Pattern 'https://github.com/advisories/|https://www.nuget.org/packages/.+vulnerab' -Quiet)) {
                throw 'Vulnerability findings require review.'
            }
            if ($code -ne 0) { throw "Exit code $code" }
            if ($step.Name -eq 'visual-regression') {
                Write-Host "Visual report: $(Join-Path $logRoot 'visual-regression/index.html')"
            }
            Write-Host "[$index/$($steps.Count)] $($step.Name) + PASSED $($watch.Elapsed.ToString('hh\:mm\:ss'))"
        } catch {
            $failed = $true
            Write-Host "[$index/$($steps.Count)] $($step.Name) ! FAILED: $_"
            if (Test-Path $log) { Get-Content $log | Out-Host }
        }
    }
} finally { Pop-Location }
if ($failed) { Write-Host 'Validation summary: FAILED'; exit 1 }
Write-Host 'Validation summary: PASSED'
exit 0
