# Exact-version supplemental upstream license evidence; not legal clearance.
function Get-OverlayPdfSupplementalLicense {
    param([string] $Package, [string] $LicenseType, [string] $License, [string] $Repository)

    if ($Package -ieq 'Markdig/1.6.0') {
        if ($LicenseType -ne 'expression' -or $License -ne 'BSD-2-Clause') {
            throw "Unexpected Markdig license metadata: $Package"
        }
        return [ordered]@{
            expression = 'BSD-2-Clause'
            file = 'Markdig.1.6.0.LICENSE.txt'
            source = 'https://github.com/xoofx/markdig/blob/1.6.0/license.txt'
            gitBlob = 'f508d41113231f34cdf1c60276c3ffc5455de0c7'
        }
    }
    if ($Package -ieq 'Microsoft.DotNet.PlatformAbstractions/1.1.0') {
        if ($LicenseType -eq 'expression' -and $License -ne 'MIT') {
            throw "Unexpected PlatformAbstractions license metadata: $Package"
        }
        # The versioned upstream project and dependencies match the published
        # package. Preserve the original nuspec; do not claim binary provenance.
        return [ordered]@{
            expression = 'MIT'
            file = 'PlatformAbstractions.1.1.0.LICENSE.txt'
            source = 'https://github.com/dotnet/core-setup/blob/v1.1.0/LICENSE'
            gitBlob = 'cd10d6977b77b98a390fb332a1bf8240d0651f66'
            sourceProject = 'https://github.com/dotnet/core-setup/blob/v1.1.0/src/Microsoft.DotNet.PlatformAbstractions/project.json'
        }
    }
    $runtimeVersion = if ($Package -match '^(Microsoft\.Extensions\.[A-Za-z0-9.]+|System\.Diagnostics\.EventLog)/11\.0\.0$') {
        '11.0.0'
    } elseif ($Package -ieq 'System.Security.Cryptography.Pkcs/6.0.5') {
        '6.0.5'
    } elseif ($Package -ieq 'System.Security.Cryptography.Xml/6.0.2') {
        '6.0.2'
    } else { $null }
    if ($null -ne $runtimeVersion -and $LicenseType -eq 'expression' -and $License -eq 'MIT' -and
        $Repository -match '^https://github\.com/dotnet/runtime(\.git)?/?$') {
        return [ordered]@{
            expression = 'MIT'
            file = 'dotnet-runtime.LICENSE.txt'
            source = "https://github.com/dotnet/runtime/blob/v$runtimeVersion/LICENSE.TXT"
            gitBlob = '984713a49622a96da110443c15477613bc12656b'
        }
    }
    return $null
}

# Compare exact file paths and bytes, not just directory presence.
function Assert-OverlayPdfNoticeTree {
    param([string] $Expected, [string] $Actual)
    $expectedRoot = (Resolve-Path -LiteralPath $Expected).ProviderPath
    $actualRoot = (Resolve-Path -LiteralPath $Actual).ProviderPath
    $expectedFiles = @(Get-ChildItem -LiteralPath $expectedRoot -File -Recurse)
    $actualFiles = @(Get-ChildItem -LiteralPath $actualRoot -File -Recurse)
    if ($expectedFiles.Count -eq 0 -or $expectedFiles.Count -ne $actualFiles.Count) {
        throw 'Notice tree file count mismatch.'
    }
    foreach ($file in $expectedFiles) {
        $relative = [IO.Path]::GetRelativePath($expectedRoot, $file.FullName)
        $target = Join-Path $actualRoot $relative
        if (-not (Test-Path -LiteralPath $target -PathType Leaf) -or
            (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -cne
            (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash) {
            throw "Notice tree file mismatch: $relative"
        }
    }
}

# Collect from the actual SDK-resolved apphost source, not a guessed SDK version.
function Write-OverlayPdfAppHostNotices {
    param([string] $AppHostSourcePath, [string] $Rid, [string] $Destination)
    if ($Rid -cnotin @('win-x64', 'linux-x64')) { throw "Unsupported apphost RID: $Rid" }
    $appHost = Get-Item -LiteralPath $AppHostSourcePath
    if ($appHost.PSIsContainer) { throw 'Apphost source is not a file.' }
    $pack = $appHost.Directory.Parent.Parent.Parent
    $relative = [IO.Path]::GetRelativePath($pack.FullName, $appHost.FullName).Replace('\', '/')
    $expectedName = if ($Rid -eq 'win-x64') { 'apphost.exe' } else { 'apphost' }
    $packId = "Microsoft.NETCore.App.Host.$Rid"
    if ($relative -cne "runtimes/$Rid/native/$expectedName" -or $pack.Parent.Name -ine $packId -or
        $pack.Name -notmatch '^\d+\.\d+\.\d+([-.][A-Za-z0-9.-]+)?$') {
        throw 'Cannot identify the exact SDK-resolved apphost pack.'
    }
    New-Item -ItemType Directory -Path $Destination | Out-Null
    $noticeFiles = [System.Collections.Generic.List[string]]::new()
    foreach ($name in @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')) {
        $candidates = @(Get-ChildItem -LiteralPath $pack.FullName -File | Where-Object { $_.Name -ieq $name })
        if ($candidates.Count -ne 1 -or $candidates[0].Length -eq 0) {
            throw "Missing or ambiguous apphost pack notice: $packId/$($pack.Name)/$name"
        }
        Copy-Item -LiteralPath $candidates[0].FullName -Destination (Join-Path $Destination $name)
        $noticeFiles.Add($name)
    }
    [ordered]@{
        package = $packId
        version = $pack.Name
        runtimeIdentifier = $Rid
        sourceAppHostSha256 = (Get-FileHash -LiteralPath $appHost.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        noticeFiles = $noticeFiles.ToArray()
        reviewStatus = 'pending'
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Destination 'apphost-inventory.json') -Encoding utf8
}
