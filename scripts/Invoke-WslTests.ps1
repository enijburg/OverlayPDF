#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()][string] $Distribution = 'Ubuntu-24.04',
    [string] $RepositoryPath,
    [switch] $IncludeVisualRegression,
    [switch] $IncludePackages,
    [switch] $IncludeRelease,
    [switch] $NoProgress,
    [ValidateSet('Debug', 'Release')][string] $Configuration = 'Release',
    [ValidateRange(95, 100)][double] $MinimumLineCoverage = 95,
    [ValidateRange(90, 100)][double] $MinimumBranchCoverage = 90
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) {
    throw 'Run this wrapper on Windows. In a Linux checkout, run scripts/Invoke-Validation.ps1 directly.'
}
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) {
    throw 'WSL is unavailable. Install WSL and the requested distribution before running this check.'
}
$root = Split-Path -Parent $PSScriptRoot
$wslArguments = @('--distribution', $Distribution)
$report = $null
$bundle = $null

Push-Location $root
try {
    # Never report success for a committed revision when the Windows build used different source.
    $status = @(& git status --porcelain=v1 --untracked-files=normal)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the working tree.' }
    if ($status.Count -gt 0) {
        throw 'WSL validation requires a clean working tree. Commit or stash local changes first.'
    }
    $revision = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40,64}$') {
        throw 'Cannot identify the current revision.'
    }

    $reportName = (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $report = Join-Path $root "artifacts/wsl-validation/$reportName"
    New-Item -ItemType Directory -Path $report | Out-Null
    $bundle = Join-Path $report 'revision.bundle'
    & git bundle create $bundle HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create the local revision bundle.' }

    if ([string]::IsNullOrWhiteSpace($RepositoryPath)) {
        $translated = @(& wsl.exe @wslArguments --exec wslpath -a -u $root)
        if ($LASTEXITCODE -ne 0 -or $translated.Count -eq 0) {
            throw 'Cannot translate the repository path. Specify -RepositoryPath with its Linux mount path.'
        }
        $RepositoryPath = $translated[-1].Trim()
    }
    if (-not $RepositoryPath.StartsWith('/')) {
        throw 'RepositoryPath must be an absolute Linux path.'
    }
    $linuxRoot = $RepositoryPath.TrimEnd('/')
    $linuxReport = "$linuxRoot/artifacts/wsl-validation/$reportName"
    $linuxBundle = "$linuxReport/revision.bundle"
    & wsl.exe @wslArguments --exec test -f $linuxBundle
    if ($LASTEXITCODE -ne 0) {
        throw "WSL cannot access the revision bundle at '$linuxBundle'. Supply the correct -RepositoryPath (for example /mnt/g/OverlayPDF)."
    }

    $invariant = [Globalization.CultureInfo]::InvariantCulture
    $line = $MinimumLineCoverage.ToString($invariant)
    $branch = $MinimumBranchCoverage.ToString($invariant)
    Write-Host "WSL distribution: $Distribution"
    Write-Host "Revision: $revision"
    Write-Host "WSL reports: $report"
    $visual = if ($IncludeVisualRegression) { 'true' } else { 'false' }
    $noProgressFlag = if ($NoProgress) { 'true' } else { 'false' }
    $packages = if ($IncludePackages) { 'true' } else { 'false' }
    $release = if ($IncludeRelease) { 'true' } else { 'false' }
    & wsl.exe @wslArguments --exec bash "$linuxRoot/scripts/Invoke-WslValidation.sh" $linuxBundle $linuxReport $revision $Configuration $line $branch $visual $noProgressFlag $packages $release
    if ($LASTEXITCODE -ne 0) { throw "Linux validation failed with exit code $LASTEXITCODE. Reports: $report" }
    Write-Host 'WSL validation summary: PASSED'
}
finally {
    if ($null -ne $bundle -and (Test-Path -LiteralPath $bundle)) {
        Remove-Item -LiteralPath $bundle -Force
    }
    Pop-Location
}
