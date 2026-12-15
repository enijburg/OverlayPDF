#requires -Version 7.0
[CmdletBinding()]
param(
    [string] $WindowsRelease,
    [string] $LinuxRelease,
    [string] $OutputFile
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'ReleaseCommon.ps1')
$version = Get-OverlayPdfVersion -Root $root
$work = $null
Push-Location $root
try {
    $revision = Get-OverlayPdfRevision

    function Resolve-Candidate([string] $Path, [string] $SearchRoot, [string] $Rid) {
        if ([string]::IsNullOrWhiteSpace($Path)) {
            if (-not (Test-Path -LiteralPath $SearchRoot -PathType Container)) {
                throw "No release validation directory found: $SearchRoot"
            }
            $match = Get-ChildItem -LiteralPath $SearchRoot -Filter 'release-manifest.json' -Recurse -File |
                Sort-Object LastWriteTimeUtc -Descending |
                Where-Object {
                    $candidate = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
                    $candidate.version -ceq $version -and $candidate.revision -ceq $revision -and
                        $candidate.nativeRuntimeIdentifier -ceq $Rid
                } | Select-Object -First 1
            if ($null -eq $match) {
                throw "No $Rid release candidate for $version at $revision. Run final-version validation first."
            }
            $Path = $match.DirectoryName
        }
        $directory = (Resolve-Path -LiteralPath $Path).ProviderPath
        $manifest = Get-Content -LiteralPath (Join-Path $directory 'release-manifest.json') -Raw | ConvertFrom-Json
        if ($manifest.version -cne $version -or $manifest.revision -cne $revision -or
            $manifest.nativeRuntimeIdentifier -cne $Rid -or $manifest.schemaVersion -ne 1 -or
            $manifest.validation.libraryPackages -cne 'passed' -or
            $manifest.validation.installedTool -cne 'passed' -or
            $manifest.validation.extractedNativeArchive -cne 'passed' -or
            $manifest.validation.dependencyLicenseFiles -cne 'passed' -or
            $manifest.validation.embeddedToolNotices -cne 'passed' -or
            $manifest.validation.nativeAppHostNotices -cne 'passed') {
            throw "Release candidate does not match the current version, revision or validated target: $directory"
        }
        return $directory
    }

    $windows = Resolve-Candidate $WindowsRelease (Join-Path $root 'artifacts/validation') 'win-x64'
    $linux = Resolve-Candidate $LinuxRelease (Join-Path $root 'artifacts/wsl-validation') 'linux-x64'
    if ([string]::IsNullOrWhiteSpace($OutputFile)) {
        $OutputFile = Join-Path $root "artifacts/release-review/OverlayPDF.$version.$($revision.Substring(0, 12)).review.zip"
    }
    $OutputFile = [IO.Path]::GetFullPath($OutputFile)
    if (Test-Path -LiteralPath $OutputFile) { throw 'Evidence output already exists.' }
    $work = Join-Path ([IO.Path]::GetTempPath()) ('overlaypdf-review-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null

    foreach ($directory in @($windows, $linux)) {
        $manifest = Get-Content -LiteralPath (Join-Path $directory 'release-manifest.json') -Raw | ConvertFrom-Json
        $destination = Join-Path $work $manifest.nativeRuntimeIdentifier
        New-Item -ItemType Directory -Path $destination | Out-Null
        foreach ($artifact in $manifest.artifacts) {
            if ($artifact.name -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$') {
                throw "Invalid release artifact name: $($artifact.name)"
            }
            $file = Join-Path $directory $artifact.name
            if ((Get-Item -LiteralPath $file).Length -ne $artifact.bytes -or
                (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $artifact.sha256) {
                throw "Artifact integrity check failed: $file"
            }
        }
        $toolNotices = "OverlayPDF.Tool.$version.third-party.zip"
        foreach ($name in @('release-manifest.json', 'SHA256SUMS', 'revision.txt',
            'library-dependencies.json', $toolNotices)) {
            Copy-Item -LiteralPath (Join-Path $directory $name) -Destination $destination
        }
        # The candidate archives are produced by the trusted local build.
        if ($manifest.nativeRuntimeIdentifier -eq 'win-x64') {
            $archive = Join-Path $directory "OverlayPDF.$version.win-x64.zip"
            $zip = [IO.Compression.ZipFile]::OpenRead($archive)
            try {
                foreach ($entry in $zip.Entries) {
                    if ($entry.FullName -notlike 'third-party/*' -or -not $entry.Name) { continue }
                    $target = [IO.Path]::GetFullPath((Join-Path $destination $entry.FullName))
                    $noticeRoot = (Join-Path $destination 'third-party') + [IO.Path]::DirectorySeparatorChar
                    if (-not $target.StartsWith($noticeRoot, [StringComparison]::Ordinal)) {
                        throw "Invalid notice path: $($entry.FullName)"
                    }
                    New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force | Out-Null
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target)
                }
            }
            finally { $zip.Dispose() }
        }
        else {
            & tar -xzf (Join-Path $directory "OverlayPDF.$version.linux-x64.tar.gz") -C $destination ./third-party
            if ($LASTEXITCODE -ne 0) { throw 'Linux notice extraction failed.' }
        }
        if (-not (Test-Path -LiteralPath (Join-Path $destination 'third-party/dependency-inventory.json') -PathType Leaf)) {
            throw 'Missing native dependency inventory.'
        }
        foreach ($name in @('apphost-inventory.json', 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')) {
            if (-not (Test-Path -LiteralPath (Join-Path $destination "third-party/native-apphost/$name") -PathType Leaf)) {
                throw "Missing exported native apphost evidence: $name"
            }
        }
        $validationSummary = Join-Path (Split-Path -Parent $directory) 'summary.json'
        if (Test-Path -LiteralPath $validationSummary -PathType Leaf) {
            Copy-Item -LiteralPath $validationSummary -Destination (Join-Path $destination 'validation-summary.json')
        }
        Write-Host "Collected $($manifest.nativeRuntimeIdentifier): $directory"
    }
    New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($OutputFile)) -Force | Out-Null
    [IO.Compression.ZipFile]::CreateFromDirectory($work, $OutputFile)
    Write-Host "Release review evidence: $OutputFile"
}
finally {
    if ($null -ne $work -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
    Pop-Location
}
