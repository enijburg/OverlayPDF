#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string] $Configuration = 'Release',
    [string] $Version,
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'ReleaseCommon.ps1')
. (Join-Path $PSScriptRoot 'ReleaseSmoke.ps1')
. (Join-Path $PSScriptRoot 'ReleaseDependencyNotices.ps1')
$Version = Get-OverlayPdfVersion -Root $root -RequestedVersion $Version
$architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture
if ($architecture -ne [Runtime.InteropServices.Architecture]::X64 -or (-not $IsWindows -and -not $IsLinux)) {
    throw 'Release validation supports native Windows x64 and Linux x64 hosts.'
}
$rid = if ($IsWindows) { 'win-x64' } else { 'linux-x64' }
$work = $null
$staging = $null
Push-Location $root
try {
    $revision = Get-OverlayPdfRevision
    $sdk = (& dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the .NET SDK.' }
    if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
        $OutputDirectory = Join-Path $root "artifacts/releases/$Version/$rid"
    }
    $OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $OutputDirectory) { throw 'Release output directory must not already exist.' }
    $work = Join-Path ([IO.Path]::GetTempPath()) ('overlaypdf-release-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null
    $release = Join-Path $work 'release'
    New-Item -ItemType Directory -Path $release | Out-Null
    $project = Join-Path $root 'src/OverlayPDF/OverlayPDF.csproj'
    $assetsFile = Join-Path $root 'src/OverlayPDF/obj/project.assets.json'
    $versionArgs = @("-p:Version=$Version", "-p:RepositoryCommit=$revision", '-p:ContinuousIntegrationBuild=true')
    $library = Join-Path $work 'library'

    # Reuse the complete independently validated library packaging workflow.
    & pwsh -NoLogo -NoProfile -File (Join-Path $PSScriptRoot 'Build-LibraryPackages.ps1') -Configuration $Configuration -Version $Version -OutputDirectory $library
    if ($LASTEXITCODE -ne 0) { throw 'Library packaging failed.' }
    foreach ($file in Get-ChildItem -LiteralPath $library -File) {
        if ($file.Extension -in @('.nupkg', '.snupkg', '.zip')) {
            Copy-Item -LiteralPath $file.FullName -Destination $release
        }
    }
    Copy-Item -LiteralPath (Join-Path $library 'dependency-inventory.json') -Destination (Join-Path $release 'library-dependencies.json')

    # Portable framework-dependent .NET tool, installed only into a temporary tool path.
    # Probe the exact tool runtime graph outside the release directory, then pack
    # again with its collected notices embedded in the final package.
    $toolProbe = Join-Path $work 'tool-probe'
    & dotnet pack $project -c $Configuration -o $toolProbe '-p:PackOverlayPdfTool=true' '-p:OverlayPdfToolNoticeProbe=true' @versionArgs
    if ($LASTEXITCODE -ne 0) { throw '.NET tool probe packing failed.' }
    $toolPackage = Join-Path $toolProbe "OverlayPDF.Tool.$Version.nupkg"
    if (-not (Test-Path -LiteralPath $toolPackage -PathType Leaf)) { throw 'Missing tool package.' }
    $toolContents = Join-Path $work 'tool-contents'
    [IO.Compression.ZipFile]::ExtractToDirectory($toolPackage, $toolContents)
    foreach ($name in @('LICENSE', 'LICENSING.md', 'TOOL_README.md', 'INSTALL.md')) {
        if (-not (Test-Path -LiteralPath (Join-Path $toolContents $name) -PathType Leaf)) { throw "Missing tool package document: $name" }
    }
    $toolManifests = @(Get-ChildItem -LiteralPath $toolContents -Filter '*.nuspec' -File)
    if ($toolManifests.Count -ne 1) { throw 'Invalid tool package manifest.' }
    [xml] $toolManifest = Get-Content -LiteralPath $toolManifests[0].FullName -Raw
    $metadata = $toolManifest.package.metadata
    if ($metadata.id -cne 'OverlayPDF.Tool' -or $metadata.version -cne $Version -or
        $metadata.license.InnerText -cne 'AGPL-3.0-only' -or $metadata.repository.commit -cne $revision -or
        $metadata.packageTypes.packageType.name -cne 'DotnetTool') {
        throw 'Incorrect tool package identity, version, license, source revision or type.'
    }
    $toolRuntime = Join-Path $toolContents 'tools/net11.0/any'
    foreach ($name in @('OverlayPDF.dll', 'OverlayPDF.deps.json', 'OverlayPDF.runtimeconfig.json',
        'OverlayPDF.Infrastructure.dll', 'OverlayPDF.Application.dll', 'OverlayPDF.Domain.dll',
        'DotnetToolSettings.xml', 'appsettings.json', 'overlaypdf.schema.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $toolRuntime $name) -PathType Leaf)) { throw "Missing portable tool asset: $name" }
    }
    $toolNotices = Join-Path $work 'tool-notices'
    Write-OverlayPdfDependencyNotices -DepsFile (Join-Path $toolRuntime 'OverlayPDF.deps.json') -AssetsFile $assetsFile -Destination $toolNotices
    & dotnet pack $project -c $Configuration -o $release '-p:PackOverlayPdfTool=true' "-p:OverlayPdfToolNoticesDirectory=$toolNotices" @versionArgs
    if ($LASTEXITCODE -ne 0) { throw 'Final .NET tool packing failed.' }
    $finalToolPackage = Join-Path $release "OverlayPDF.Tool.$Version.nupkg"
    $finalToolContents = Join-Path $work 'final-tool-contents'
    [IO.Compression.ZipFile]::ExtractToDirectory($finalToolPackage, $finalToolContents)
    $finalManifests = @(Get-ChildItem -LiteralPath $finalToolContents -Filter '*.nuspec' -File)
    if ($finalManifests.Count -ne 1 -or
        (Get-FileHash -LiteralPath $finalManifests[0].FullName -Algorithm SHA256).Hash -cne
        (Get-FileHash -LiteralPath $toolManifests[0].FullName -Algorithm SHA256).Hash) {
        throw 'Final tool package manifest differs from the reviewed probe.'
    }
    $finalToolRuntime = Join-Path $finalToolContents 'tools/net11.0/any'
    foreach ($name in @('LICENSE', 'LICENSING.md', 'TOOL_README.md', 'INSTALL.md')) {
        if (-not (Test-Path -LiteralPath (Join-Path $finalToolContents $name) -PathType Leaf)) { throw "Missing final tool package document: $name" }
        if ((Get-FileHash -LiteralPath (Join-Path $toolContents $name) -Algorithm SHA256).Hash -cne
            (Get-FileHash -LiteralPath (Join-Path $finalToolContents $name) -Algorithm SHA256).Hash) {
            throw "Final tool package document differs from the probe: $name"
        }
    }
    if ((Get-FileHash -LiteralPath (Join-Path $toolRuntime 'OverlayPDF.deps.json') -Algorithm SHA256).Hash -cne
        (Get-FileHash -LiteralPath (Join-Path $finalToolRuntime 'OverlayPDF.deps.json') -Algorithm SHA256).Hash) {
        throw 'Final tool runtime dependency graph differs from the notice probe.'
    }
    foreach ($name in @('OverlayPDF.dll', 'OverlayPDF.runtimeconfig.json', 'OverlayPDF.Infrastructure.dll',
        'OverlayPDF.Application.dll', 'OverlayPDF.Domain.dll', 'DotnetToolSettings.xml', 'appsettings.json', 'overlaypdf.schema.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $finalToolRuntime $name) -PathType Leaf)) { throw "Missing final portable tool asset: $name" }
    }
    Assert-OverlayPdfNoticeTree -Expected $toolNotices -Actual (Join-Path $finalToolContents 'third-party')
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $finalToolContents 'third-party'), (Join-Path $release "OverlayPDF.Tool.$Version.third-party.zip"))

    $feed = [Security.SecurityElement]::Escape($release)
    $nugetConfig = Join-Path $work 'NuGet.Config'
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="release-local" value="$feed" />
  </packageSources>
  <auditSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </auditSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="release-local"><package pattern="OverlayPDF.*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $nugetConfig -Encoding utf8
    $installed = Join-Path $work 'installed-tool'
    $previousCache = $env:NUGET_PACKAGES
    try {
        $env:NUGET_PACKAGES = Join-Path $work 'tool-cache'
        & dotnet tool install OverlayPDF.Tool --version $Version --tool-path $installed --configfile $nugetConfig
        if ($LASTEXITCODE -ne 0) { throw 'Local tool installation failed.' }
        $shimName = if ($IsWindows) { 'overlaypdf.exe' } else { 'overlaypdf' }
        $shim = Join-Path $installed $shimName
        Invoke-OverlayPdfReleaseSmoke -Executable $shim -Version $Version -WorkingDirectory (Join-Path $work 'tool-smoke')
        & dotnet tool uninstall OverlayPDF.Tool --tool-path $installed
        if ($LASTEXITCODE -ne 0 -or (Test-Path -LiteralPath $shim)) { throw 'Temporary tool uninstall failed.' }
    }
    finally { $env:NUGET_PACKAGES = $previousCache }

    # Publish and test only the current native host; never claim an unexecuted RID passed.
    $publish = Join-Path $work 'publish'
    $appHostEvidence = Join-Path $work 'apphost-source.txt'
    & dotnet publish $project -c $Configuration -r $rid --self-contained false -o $publish "-p:OverlayPdfAppHostEvidenceFile=$appHostEvidence" @versionArgs
    if ($LASTEXITCODE -ne 0) { throw "Native publish failed: $rid" }
    foreach ($file in @('LICENSE', 'docs/library/LICENSING.md', 'docs/release/INSTALL.md')) {
        Copy-Item -LiteralPath (Join-Path $root $file) -Destination $publish
    }
    $examples = Join-Path $publish 'examples/templates'
    New-Item -ItemType Directory -Path $examples -Force | Out-Null
    foreach ($name in @('standalone.json', 'stationery.json', 'layout.css', 'report.md', 'stationery-first.md', 'stationery-continuation.md')) {
        $source = Join-Path $root "examples/templates/$name"
        if ($name.EndsWith('.json', [StringComparison]::Ordinal)) {
            (Get-Content -LiteralPath $source -Raw).Replace('../../src/OverlayPDF/overlaypdf.schema.json', '../../overlaypdf.schema.json') |
                Set-Content -LiteralPath (Join-Path $examples $name) -Encoding utf8
        }
        else { Copy-Item -LiteralPath $source -Destination $examples }
    }
    Write-OverlayPdfDependencyNotices -DepsFile (Join-Path $publish 'OverlayPDF.deps.json') -AssetsFile $assetsFile -Destination (Join-Path $publish 'third-party')
    $appHostSource = (Get-Content -LiteralPath $appHostEvidence -Raw).Trim()
    Write-OverlayPdfAppHostNotices -AppHostSourcePath $appHostSource -Rid $rid -Destination (Join-Path $publish 'third-party/native-apphost')
    $nativeName = "OverlayPDF.$Version.$rid"
    $extracted = Join-Path $work 'extracted'
    if ($IsWindows) {
        $archive = Join-Path $release "$nativeName.zip"
        [IO.Compression.ZipFile]::CreateFromDirectory($publish, $archive)
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $extracted)
        $native = Join-Path $extracted 'OverlayPDF.exe'
    }
    else {
        $archive = Join-Path $release "$nativeName.tar.gz"
        & tar -czf $archive -C $publish .
        if ($LASTEXITCODE -ne 0) { throw 'Linux archive creation failed.' }
        New-Item -ItemType Directory -Path $extracted | Out-Null
        & tar -xzf $archive -C $extracted
        if ($LASTEXITCODE -ne 0) { throw 'Linux archive extraction failed.' }
        $native = Join-Path $extracted 'OverlayPDF'
    }
    foreach ($name in @('appsettings.json', 'overlaypdf.schema.json', 'LICENSE', 'LICENSING.md', 'INSTALL.md',
        'third-party/dependency-inventory.json', 'examples/templates/standalone.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $extracted $name) -PathType Leaf)) { throw "Missing archive asset: $name" }
    }
    Assert-OverlayPdfNoticeTree -Expected (Join-Path $publish 'third-party') -Actual (Join-Path $extracted 'third-party')
    Invoke-OverlayPdfReleaseSmoke -Executable $native -Version $Version -WorkingDirectory (Join-Path $work 'native-smoke')

    # Hash only release deliverables, not validation workspaces or smoke-test PDFs.
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $release
    Copy-Item -LiteralPath (Join-Path $root 'docs/library/LICENSING.md') -Destination $release
    Copy-Item -LiteralPath (Join-Path $root 'docs/release/INSTALL.md') -Destination $release
    $revision | Set-Content -LiteralPath (Join-Path $release 'revision.txt') -Encoding ascii
    $artifacts = @(Get-ChildItem -LiteralPath $release -File | Sort-Object Name | ForEach-Object {
        [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    })
    $manifestPath = Join-Path $release 'release-manifest.json'
    [ordered]@{
        schemaVersion = 1
        application = 'OverlayPDF'
        version = $Version
        revision = $revision
        targetFramework = 'net11.0'
        nativeRuntimeIdentifier = $rid
        sdk = $sdk
        configuration = $Configuration
        frameworkDependent = $true
        validation = [ordered]@{
            libraryPackages = 'passed'
            installedTool = 'passed'
            extractedNativeArchive = 'passed'
            dependencyLicenseFiles = 'passed'
            embeddedToolNotices = 'passed'
            nativeAppHostNotices = 'passed'
        }
        licensingReview = 'pending'
        signing = 'unsigned'
        artifacts = $artifacts
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding utf8

    $sums = @(Get-ChildItem -LiteralPath $release -File | Sort-Object Name | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
    })
    $sums | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS') -Encoding ascii
    $parent = [IO.Path]::GetDirectoryName($OutputDirectory)
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    $staging = Join-Path $parent ('.overlaypdf-release-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $staging | Out-Null
    foreach ($file in Get-ChildItem -LiteralPath $release -File) {
        Copy-Item -LiteralPath $file.FullName -Destination $staging
    }
    foreach ($line in Get-Content -LiteralPath (Join-Path $staging 'SHA256SUMS')) {
        $parts = $line -split '  ', 2
        if ($parts.Count -ne 2 -or
            (Get-FileHash -LiteralPath (Join-Path $staging $parts[1]) -Algorithm SHA256).Hash.ToLowerInvariant() -cne $parts[0]) {
            throw "Release staging checksum mismatch: $line"
        }
    }
    [IO.Directory]::Move($staging, $OutputDirectory)
    $staging = $null
    Write-Host "Release package validation: PASSED ($Version at $revision, $rid)"
    Write-Host "Artifacts: $OutputDirectory"
}
finally {
    if ($null -ne $staging -and (Test-Path -LiteralPath $staging)) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
    if ($null -ne $work -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
    Pop-Location
}
