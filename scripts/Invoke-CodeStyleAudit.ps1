#requires -Version 7.0
[CmdletBinding()]
param(
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
Get-Command dotnet -ErrorAction Stop | Out-Null

$root = Split-Path -Parent $PSScriptRoot
$reportRoot = Join-Path $root ('artifacts/code-style-audit/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$diagnostics = @(
    'IDE0016', 'IDE0017', 'IDE0018', 'IDE0019', 'IDE0020', 'IDE0029',
    'IDE0030', 'IDE0031', 'IDE0034', 'IDE0038', 'IDE0042', 'IDE0054',
    'IDE0056', 'IDE0057', 'IDE0066', 'IDE0071', 'IDE0074', 'IDE0075',
    'IDE0078', 'IDE0080', 'IDE0083', 'IDE0090', 'IDE0170', 'IDE0260',
    'IDE0161', 'IDE0130', 'IDE0005', 'IDE0270', 'IDE0290', 'IDE0300', 'IDE0301', 'IDE0302', 'IDE0303',
    'IDE0304', 'IDE0305', 'IDE0306', 'IDE0360', 'IDE0370', 'IDE1005'
)

function Invoke-StyleAudit {
    param(
        [string] $Project,
        [string] $ReportName,
        [string[]] $Exclude = @()
    )

    $report = Join-Path $reportRoot $ReportName
    New-Item -ItemType Directory -Path $report -Force | Out-Null
    $formatArgs = @('format', 'style', $Project, '--verify-no-changes',
        '--severity', 'info', '--report', $report, '--diagnostics') + $diagnostics
    if ($NoRestore) {
        $formatArgs += '--no-restore'
    }
    if ($Exclude.Count -gt 0) {
        $formatArgs += @('--exclude') + $Exclude
    }

    Write-Host "Checking $Project; report: $report"
    & dotnet @formatArgs | Out-Host
    return $LASTEXITCODE
}

Push-Location $root
try {
    $targets = @('OverlayPDF.slnx')

    $exitCode = 0
    foreach ($target in $targets) {
        $name = [IO.Path]::GetFileNameWithoutExtension($target)
        $result = Invoke-StyleAudit -Project $target -ReportName $name
        if ($exitCode -eq 0) { $exitCode = $result }
    }
    Write-Host "Audit reports: $reportRoot"
    if ($exitCode -ne 0) {
        Write-Host 'Review style findings or tool errors. No source files were rewritten by the audit.'
    }
}
finally {
    Pop-Location
}
exit $exitCode
