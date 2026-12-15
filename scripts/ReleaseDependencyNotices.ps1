# Record package metadata and copy available license/notice files for the actual
# published runtime dependency graph. This is inventory collection, not legal clearance.
. (Join-Path $PSScriptRoot 'ReleaseLicenseEvidence.ps1')

function Write-OverlayPdfDependencyNotices {
    param([string] $DepsFile, [string] $AssetsFile, [string] $Destination)

    $deps = Get-Content -LiteralPath $DepsFile -Raw | ConvertFrom-Json -AsHashtable
    $assets = Get-Content -LiteralPath $AssetsFile -Raw | ConvertFrom-Json -AsHashtable
    New-Item -ItemType Directory -Path $Destination | Out-Null
    $inventory = [System.Collections.Generic.List[object]]::new()

    foreach ($key in @($deps.libraries.Keys | Sort-Object)) {
        if ($deps.libraries[$key].type -ne 'package') { continue }
        $library = $assets.libraries[$key]
        if ($null -eq $library -or [string]::IsNullOrWhiteSpace($library.path)) {
            throw "Published dependency is missing from restore assets: $key"
        }

        $packageDirectory = $null
        foreach ($folder in $assets.packageFolders.Keys) {
            $candidate = Join-Path $folder $library.path
            if (Test-Path -LiteralPath $candidate -PathType Container) {
                $packageDirectory = [IO.Path]::GetFullPath($candidate)
                break
            }
        }
        if ($null -eq $packageDirectory) { throw "Cannot locate restored package: $key" }

        $manifestFiles = @(Get-ChildItem -LiteralPath $packageDirectory -Filter '*.nuspec' -File)
        if ($manifestFiles.Count -ne 1) { throw "Missing or ambiguous nuspec: $key" }
        $manifestFile = $manifestFiles[0]
        [xml] $manifest = Get-Content -LiteralPath $manifestFile.FullName -Raw
        $metadata = $manifest.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']")
        if ($null -eq $metadata) { throw "Invalid package metadata: $key" }
        $license = $metadata.SelectSingleNode("*[local-name()='license']")
        $licenseUrl = $metadata.SelectSingleNode("*[local-name()='licenseUrl']")
        $repository = $metadata.SelectSingleNode("*[local-name()='repository']")
        $projectUrl = $metadata.SelectSingleNode("*[local-name()='projectUrl']")
        $licenseType = if ($null -ne $license) { $license.GetAttribute('type') } else { $null }
        $licenseValue = if ($null -ne $license) { $license.InnerText } else { $null }
        $packageName = $key.Replace('/', '.')
        $noticeDirectory = Join-Path $Destination $packageName
        New-Item -ItemType Directory -Path $noticeDirectory | Out-Null
        Copy-Item -LiteralPath $manifestFile.FullName -Destination $noticeDirectory

        $notices = [System.Collections.Generic.List[string]]::new()
        $declaredLicenseFound = $false
        $hasLicenseText = $false
        foreach ($file in Get-ChildItem -LiteralPath $packageDirectory -File -Recurse) {
            $relative = [IO.Path]::GetRelativePath($packageDirectory, $file.FullName).Replace('\', '/')
            $isDeclaredLicense = $licenseType -eq 'file' -and
                $relative -eq $licenseValue.Replace('\', '/')
            if (-not $isDeclaredLicense -and
                $file.Name -notmatch '^(LICENSE|LICENCE|COPYING|NOTICE|THIRD[-_. ]?PARTY[-_. ]?NOTICES?)([._-].*)?$' -and
                $relative -notmatch '(^|/)licenses?/') {
                continue
            }
            $target = Join-Path $noticeDirectory $relative
            New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $target
            $notices.Add($relative)
            if ($isDeclaredLicense -and $file.Length -gt 0) { $declaredLicenseFound = $true }
            if ($file.Length -gt 0 -and ($isDeclaredLicense -or
                $file.Name -match '^(LICENSE|LICENCE|COPYING)([._-].*)?$')) {
                $hasLicenseText = $true
            }
        }

        if ($licenseType -eq 'file' -and -not $declaredLicenseFound) {
            throw "Missing or empty declared license file: $key ($licenseValue)"
        }
        $repositoryUrl = if ($null -ne $repository) { $repository.GetAttribute('url') } else { $null }
        $supplement = Get-OverlayPdfSupplementalLicense -Package $key -LicenseType $licenseType -License $licenseValue -Repository $repositoryUrl
        if ($null -ne $supplement) {
            $source = Join-Path (Join-Path $PSScriptRoot '../docs/release/licenses') $supplement.file
            if (-not (Test-Path -LiteralPath $source -PathType Leaf) -or (Get-Item -LiteralPath $source).Length -eq 0) {
                throw "Missing reviewed upstream license text: $key"
            }
            $supplementDirectory = Join-Path $noticeDirectory 'upstream-license'
            New-Item -ItemType Directory -Path $supplementDirectory | Out-Null
            Copy-Item -LiteralPath $source -Destination $supplementDirectory
            $supplement.file = "upstream-license/$($supplement.file)"
            $hasLicenseText = $true
        }
        if (-not $hasLicenseText) {
            throw "No license text collected for published dependency: $key. Review the exact version and supply its upstream license."
        }
        if ([string]::IsNullOrWhiteSpace($licenseValue) -and $null -eq $supplement -and
            ($null -eq $licenseUrl -or [string]::IsNullOrWhiteSpace($licenseUrl.InnerText))) {
            throw "No package license metadata or reviewed supplemental provenance: $key"
        }

        $inventory.Add([ordered]@{
            package = $key
            licenseType = $licenseType
            license = $licenseValue
            licenseUrl = if ($null -ne $licenseUrl) { $licenseUrl.InnerText } else { $null }
            repository = $repositoryUrl
            repositoryCommit = if ($null -ne $repository) { $repository.GetAttribute('commit') } else { $null }
            supplementalLicense = $supplement
            projectUrl = if ($null -ne $projectUrl) { $projectUrl.InnerText } else { $null }
            availableNoticeFiles = @($notices | Sort-Object)
            reviewStatus = 'pending'
        })
    }

    if ($inventory.Count -eq 0) { throw 'The published runtime dependency inventory is empty.' }
    ConvertTo-Json -InputObject @($inventory.ToArray()) -Depth 6 |
        Set-Content -LiteralPath (Join-Path $Destination 'dependency-inventory.json') -Encoding utf8
}
