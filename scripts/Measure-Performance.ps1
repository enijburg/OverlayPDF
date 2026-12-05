#requires -Version 7.0
[CmdletBinding()]
param(
    [int[]] $SectionCounts = @(1, 10, 100),
    [ValidateRange(1, 100)][int] $Iterations = 5,
    [ValidateSet('Startup', 'Markdown', 'Stationery', 'Stamp', 'Rich')]
    [string[]] $Profiles = @('Startup', 'Markdown', 'Stationery', 'Stamp', 'Rich'),
    [ValidateRange(1, 100)][int] $ProfileIterations = 2,
    [ValidateRange(0, 10)][int] $Warmups = 1,
    [ValidateSet('Timing', 'Profile', 'Both')][string] $Mode = 'Both',
    [ValidateRange(1, 3600)][int] $TimeoutSeconds = 300,
    [switch] $SkipBuild,
    [string] $Baseline,
    [string] $OutputDirectory,
    [string] $PythonExecutable
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($SectionCounts.Count -eq 0 -or ($SectionCounts | Where-Object { $_ -lt 1 -or $_ -gt 1000 })) {
    throw 'Section counts must be between 1 and 1000.'
}
if ($Profiles.Count -eq 0) { throw 'Select at least one benchmark profile.' }
if ($SkipBuild -and $Baseline) { throw 'Baseline comparison requires a fresh build.' }
if (-not $PythonExecutable) {
    $PythonExecutable = if ($IsWindows) { 'python' } else { 'python3' }
}
if (-not (Get-Command $PythonExecutable -ErrorAction SilentlyContinue)) {
    throw 'Python 3.10+ is required for the benchmark harness. Install Python or specify -PythonExecutable.'
}
& $PythonExecutable -c 'import sys; sys.exit(0 if sys.version_info >= (3, 10) else 1)'
if ($LASTEXITCODE -ne 0) { throw 'Python 3.10+ is required.' }

$harness = Join-Path $PSScriptRoot 'performance'
& $PythonExecutable -m unittest discover -s $harness -p 'test_*.py' -v
if ($LASTEXITCODE -ne 0) { throw 'Performance harness self-tests failed.' }

$arguments = @((Join-Path $harness 'measure.py'), '--sections')
$arguments += @($SectionCounts | ForEach-Object { [string] $_ })
$arguments += @('--profiles')
$arguments += @($Profiles | ForEach-Object { $_.ToLowerInvariant() })
$arguments += @('--iterations', [string] $Iterations, '--profile-iterations', [string] $ProfileIterations,
    '--warmups', [string] $Warmups, '--mode', $Mode.ToLowerInvariant(), '--timeout', [string] $TimeoutSeconds)
if ($SkipBuild) { $arguments += '--skip-build' }
if ($Baseline) { $arguments += @('--baseline', $Baseline) }
if ($OutputDirectory) { $arguments += @('--output', $OutputDirectory) }

& $PythonExecutable @arguments
if ($LASTEXITCODE -ne 0) { throw "Performance measurement failed with exit code $LASTEXITCODE. See the retained report." }
