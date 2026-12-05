# Shared release version and clean-source checks; dot-source from packaging scripts.
function Get-OverlayPdfVersion {
    param([string] $Root, [string] $RequestedVersion)
    if ([string]::IsNullOrWhiteSpace($RequestedVersion)) {
        [xml] $versionProps = Get-Content -LiteralPath (Join-Path $Root 'Version.props') -Raw
        $RequestedVersion = [string] $versionProps.Project.PropertyGroup.OverlayPdfVersion
    }
    # Keep package names and the CLI informational version identical to NuGet's normalized SemVer.
    $prerelease = ($RequestedVersion -split '-', 2 | Select-Object -Skip 1) -split '\.'
    if ($RequestedVersion -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9a-z-]+(\.[0-9a-z-]+)*)?
        throw 'Version must be a normalized three-component SemVer with optional lowercase prerelease identifiers, without build metadata.'
    }
    return $RequestedVersion
}

function Get-OverlayPdfRevision {
    $status = @(& git status --porcelain=v1 --untracked-files=normal)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the working tree.' }
    if ($status.Count -gt 0) { throw 'Packaging requires a clean committed working tree so binaries and corresponding source have the same revision.' }
    $revision = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40,64}$') {
        throw 'Cannot identify the package revision.'
    }
    return $revision
}
 -or
        @($prerelease | Where-Object { $_ -match '^0[0-9]+
        throw 'Version must be a normalized three-component SemVer with optional lowercase prerelease identifiers, without build metadata.'
    }
    return $RequestedVersion
}

function Get-OverlayPdfRevision {
    $status = @(& git status --porcelain=v1 --untracked-files=normal)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the working tree.' }
    if ($status.Count -gt 0) { throw 'Packaging requires a clean committed working tree so binaries and corresponding source have the same revision.' }
    $revision = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40,64}$') {
        throw 'Cannot identify the package revision.'
    }
    return $revision
}
 }).Count -gt 0) {
        throw 'Version must be a normalized three-component SemVer with optional lowercase prerelease identifiers, without build metadata.'
    }
    return $RequestedVersion
}

function Get-OverlayPdfRevision {
    $status = @(& git status --porcelain=v1 --untracked-files=normal)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the working tree.' }
    if ($status.Count -gt 0) { throw 'Packaging requires a clean committed working tree so binaries and corresponding source have the same revision.' }
    $revision = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40,64}$') {
        throw 'Cannot identify the package revision.'
    }
    return $revision
}
