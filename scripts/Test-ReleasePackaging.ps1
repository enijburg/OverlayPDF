#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseCommon.ps1')
. (Join-Path $PSScriptRoot 'ReleaseDependencyNotices.ps1')
$work = Join-Path ([IO.Path]::GetTempPath()) ('overlaypdf-release-harness-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    '<Project><PropertyGroup><OverlayPdfVersion>1.2.3-preview.2</OverlayPdfVersion></PropertyGroup></Project>' |
        Set-Content -LiteralPath (Join-Path $work 'Version.props') -Encoding utf8
    if ((Get-OverlayPdfVersion -Root $work) -cne '1.2.3-preview.2') { throw 'Default version resolution failed.' }
    foreach ($valid in @('1.0.0', '1.0.0-rc.1', '1.0.0-preview-01')) {
        if ((Get-OverlayPdfVersion -Root $work -RequestedVersion $valid) -cne $valid) { throw "Version changed: $valid" }
    }
    foreach ($invalid in @('1.0', '01.0.0', '1.0.0+build', '1.0.0-preview.01', '1.0.0-RC.1', '1.0.0-')) {
        $rejected = $false
        try { $null = Get-OverlayPdfVersion -Root $work -RequestedVersion $invalid }
        catch { $rejected = $true }
        if (-not $rejected) { throw "Invalid version was accepted: $invalid" }
    }

    $cache = Join-Path $work 'cache'
    $package = Join-Path $cache 'example.dependency/1.2.3'
    New-Item -ItemType Directory -Path (Join-Path $package 'docs') -Force | Out-Null
    @'
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>Example.Dependency</id><version>1.2.3</version>
    <license type="file">docs/terms.txt</license>
    <repository url="https://example.invalid/repo" />
  </metadata>
</package>
'@ | Set-Content -LiteralPath (Join-Path $package 'example.dependency.nuspec') -Encoding utf8
    'Example license' | Set-Content -LiteralPath (Join-Path $package 'docs/terms.txt') -Encoding utf8
    'Example notice' | Set-Content -LiteralPath (Join-Path $package 'NOTICE.txt') -Encoding utf8
    'Not a notice' | Set-Content -LiteralPath (Join-Path $package 'unrelated.txt') -Encoding utf8
    $depsFile = Join-Path $work 'app.deps.json'
    $assetsFile = Join-Path $work 'project.assets.json'
    @{
        libraries = @{
            'Example.Dependency/1.2.3' = @{ type = 'package' }
            'OverlayPDF/1.0.0' = @{ type = 'project' }
        }
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $depsFile -Encoding utf8
    @{
        libraries = @{ 'Example.Dependency/1.2.3' = @{ type = 'package'; path = 'example.dependency/1.2.3' } }
        packageFolders = @{ $cache = @{} }
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $assetsFile -Encoding utf8
    $destination = Join-Path $work 'notices'
    Write-OverlayPdfDependencyNotices -DepsFile $depsFile -AssetsFile $assetsFile -Destination $destination
    $inventory = @(Get-Content -LiteralPath (Join-Path $destination 'dependency-inventory.json') -Raw | ConvertFrom-Json)
    if ($inventory.Count -ne 1 -or $inventory[0].package -cne 'Example.Dependency/1.2.3' -or
        $inventory[0].licenseType -cne 'file' -or $inventory[0].license -cne 'docs/terms.txt' -or
        $inventory[0].reviewStatus -cne 'pending') {
        throw 'Dependency license inventory did not preserve the source metadata.'
    }
    $notices = Join-Path $destination 'Example.Dependency.1.2.3'
    foreach ($name in @('example.dependency.nuspec', 'docs/terms.txt', 'NOTICE.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $notices $name) -PathType Leaf)) { throw "Missing notice: $name" }
    }
    if (Test-Path -LiteralPath (Join-Path $notices 'unrelated.txt')) { throw 'Unrelated package content was copied.' }
    if (@($inventory[0].availableNoticeFiles).Count -ne 2) { throw 'Unexpected notice-file inventory.' }

    $copied = Join-Path $work 'notice-copy'
    Copy-Item -LiteralPath $destination -Destination $copied -Recurse
    Assert-OverlayPdfNoticeTree -Expected $destination -Actual $copied
    'Tampered' | Set-Content -LiteralPath (Join-Path $copied 'Example.Dependency.1.2.3/NOTICE.txt')
    $rejected = $false
    try { Assert-OverlayPdfNoticeTree -Expected $destination -Actual $copied }
    catch {
        if ($_.Exception.Message -notmatch 'Notice tree file mismatch') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Tampered notice was accepted.' }

    Remove-Item -LiteralPath (Join-Path $package 'docs/terms.txt')
    $rejected = $false
    try { Write-OverlayPdfDependencyNotices -DepsFile $depsFile -AssetsFile $assetsFile -Destination (Join-Path $work 'missing-license') }
    catch {
        if ($_.Exception.Message -notmatch 'Missing or empty declared license file') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Missing declared license was accepted.' }

    $markdig = Get-OverlayPdfSupplementalLicense -Package 'Markdig/1.6.0' -LicenseType 'expression' -License 'BSD-2-Clause'
    if ($markdig.expression -cne 'BSD-2-Clause' -or $markdig.source -notmatch '/1\.6\.0/') { throw 'Incorrect Markdig license evidence.' }
    if ($null -ne (Get-OverlayPdfSupplementalLicense -Package 'Markdig/1.6.1' -LicenseType 'expression' -License 'BSD-2-Clause')) {
        throw 'Unreviewed Markdig version accepted.'
    }
    $legacy = Get-OverlayPdfSupplementalLicense -Package 'Microsoft.DotNet.PlatformAbstractions/1.1.0'
    if ($legacy.expression -cne 'MIT' -or $legacy.source -notmatch '/v1\.1\.0/') { throw 'Missing legacy package provenance.' }
    $runtime = Get-OverlayPdfSupplementalLicense -Package 'Microsoft.Extensions.Hosting/11.0.0' -LicenseType 'expression' -License 'MIT' -Repository 'https://github.com/dotnet/runtime'
    if ($runtime.expression -cne 'MIT' -or $runtime.source -notmatch '/v11\.0\.0/') { throw 'Missing runtime license evidence.' }
    if ($null -ne (Get-OverlayPdfSupplementalLicense -Package 'Microsoft.Extensions.Hosting/11.0.0' -LicenseType 'expression' -License 'MIT' -Repository 'https://example.invalid/repo')) {
        throw 'Uncorroborated runtime package provenance accepted.'
    }

    $pack = Join-Path $work 'packs/Microsoft.NETCore.App.Host.linux-x64/11.0.0'
    $nativeDirectory = Join-Path $pack 'runtimes/linux-x64/native'
    New-Item -ItemType Directory -Path $nativeDirectory -Force | Out-Null
    $hostPath = Join-Path $nativeDirectory 'apphost'
    'synthetic apphost' | Set-Content -LiteralPath $hostPath
    'synthetic license' | Set-Content -LiteralPath (Join-Path $pack 'LICENSE.TXT')
    'synthetic third party notice' | Set-Content -LiteralPath (Join-Path $pack 'THIRD-PARTY-NOTICES.TXT')
    $hostNotices = Join-Path $work 'host-notices'
    Write-OverlayPdfAppHostNotices -AppHostSourcePath $hostPath -Rid 'linux-x64' -Destination $hostNotices
    $hostInventory = Get-Content -LiteralPath (Join-Path $hostNotices 'apphost-inventory.json') -Raw | ConvertFrom-Json
    if ($hostInventory.package -cne 'Microsoft.NETCore.App.Host.linux-x64' -or $hostInventory.version -cne '11.0.0' -or
        $hostInventory.reviewStatus -cne 'pending' -or @($hostInventory.noticeFiles).Count -ne 2) {
        throw 'Incorrect native apphost notice inventory.'
    }
    Remove-Item -LiteralPath (Join-Path $pack 'THIRD-PARTY-NOTICES.TXT')
    $rejected = $false
    try { Write-OverlayPdfAppHostNotices -AppHostSourcePath $hostPath -Rid 'linux-x64' -Destination (Join-Path $work 'host-missing') }
    catch {
        if ($_.Exception.Message -notmatch 'Missing or ambiguous apphost pack notice') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Missing native apphost notice accepted.' }

    Remove-Item -LiteralPath $package -Recurse -Force
    $rejected = $false
    try {
        Write-OverlayPdfDependencyNotices -DepsFile $depsFile -AssetsFile $assetsFile -Destination (Join-Path $work 'missing')
    }
    catch {
        if ($_.Exception.Message -notmatch 'Cannot locate restored package') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'A missing restored dependency was not rejected.' }
    Write-Host 'Release packaging harness: PASSED'
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
