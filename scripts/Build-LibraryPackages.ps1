#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string] $Configuration = 'Release',
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$')]
    [string] $Version = '1.0.0-preview.1',
    [string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path -Parent $PSScriptRoot
$work = $null
Push-Location $root
try {
    $status = @(& git status --porcelain=v1 --untracked-files=normal)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the working tree.' }
    if ($status.Count -gt 0) { throw 'Package validation requires a clean committed working tree so binaries and corresponding source have the same revision.' }
    $revision = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40,64}$') { throw 'Cannot identify the package revision.' }
    if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
        $OutputDirectory = Join-Path $root ('artifacts/packages/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    }
    $OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $OutputDirectory) {
        if (-not (Test-Path -LiteralPath $OutputDirectory -PathType Container) -or
            @(Get-ChildItem -LiteralPath $OutputDirectory -Force).Count -gt 0) {
            throw 'Package output must be a new or empty directory.'
        }
    }
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $work = Join-Path ([IO.Path]::GetTempPath()) ('overlaypdf-package-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null

    $packages = @(
        @{ Project = 'OverlayPDF.Domain'; Id = 'OverlayPDF.Domain'; Dependencies = @() },
        @{ Project = 'OverlayPDF.Application'; Id = 'OverlayPDF.Application'; Dependencies = @('OverlayPDF.Domain') },
        @{ Project = 'OverlayPDF.Infrastructure'; Id = 'OverlayPDF.Library'; Dependencies = @('OverlayPDF.Domain', 'OverlayPDF.Application') }
    )

    foreach ($package in $packages) {
        Write-Host "Packing $($package.Id) $Version"
        & dotnet pack "src/$($package.Project)/$($package.Project).csproj" -c $Configuration -o $OutputDirectory "-p:Version=$Version" "-p:RepositoryCommit=$revision" '-p:ContinuousIntegrationBuild=true'
        if ($LASTEXITCODE -ne 0) { throw "Packing failed: $($package.Id)" }
        $file = Join-Path $OutputDirectory "$($package.Id).$Version.nupkg"
        $symbols = Join-Path $OutputDirectory "$($package.Id).$Version.snupkg"
        if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or -not (Test-Path -LiteralPath $symbols -PathType Leaf)) {
            throw "Missing package or symbols: $($package.Id)"
        }

        $zip = [IO.Compression.ZipFile]::OpenRead($file)
        try {
            $entries = @($zip.Entries | ForEach-Object FullName)
            foreach ($required in @('LICENSE', 'LICENSING.md', 'PACKAGE_README.md',
                "lib/net11.0/$($package.Project).dll", "lib/net11.0/$($package.Project).xml")) {
                if ($entries -cnotcontains $required) { throw "Missing '$required' in $file" }
            }
            if ($entries -contains 'lib/net11.0/OverlayPDF.dll') { throw 'A library package must not contain the CLI assembly.' }
            $nuspec = @($zip.Entries | Where-Object { $_.FullName -like '*.nuspec' })
            if ($nuspec.Count -ne 1) { throw "Invalid package manifest: $file" }
            $reader = [IO.StreamReader]::new($nuspec[0].Open())
            try { [xml] $manifest = $reader.ReadToEnd() }
            finally { $reader.Dispose() }
            $metadata = $manifest.package.metadata
            if ($metadata.id -cne $package.Id -or $metadata.version -cne $Version -or
                $metadata.license.InnerText -cne 'AGPL-3.0-only' -or
                $metadata.repository.commit -cne $revision -or
                $metadata.repository.url -cne 'https://github.com/enijburg/OverlayPDF') {
                throw "Incorrect package identity, license or source metadata: $file"
            }
            $dependencies = @($metadata.SelectNodes(".//*[local-name()='dependency']"))
            $actual = @($dependencies | Where-Object { $_.id -like 'OverlayPDF.*' } | ForEach-Object id | Sort-Object -Unique)
            $expected = @($package.Dependencies | Sort-Object)
            if (($expected -join '|') -cne ($actual -join '|')) {
                throw "Incorrect OverlayPDF package dependency graph: $file"
            }
            foreach ($dependency in $dependencies | Where-Object { $_.id -like 'OverlayPDF.*' }) {
                if ($dependency.version -notin @($Version, "[$Version]", "[$Version, )", "[$Version,)")) {
                    throw "Mismatched dependency version for $($dependency.id): $($dependency.version)"
                }
            }
            if ($package.Id -eq 'OverlayPDF.Library') {
                foreach ($id in @('itext', 'itext.bouncy-castle-adapter', 'itext.pdfhtml', 'Markdig', 'Microsoft.Extensions.DependencyModel', 'Microsoft.Extensions.Logging')) {
                    if ($id -notin @($dependencies | ForEach-Object id)) { throw "Missing rendering dependency: $id" }
                }
            }
        }
        finally { $zip.Dispose() }
    }

    # The consumer lives outside the repository and references packages only. An isolated
    # NuGet cache and source mapping ensure an existing package cannot hide a broken pack.
    Copy-Item (Join-Path $PSScriptRoot 'package-smoke/Consumer.csproj.template') (Join-Path $work 'Consumer.csproj')
    Copy-Item (Join-Path $PSScriptRoot 'package-smoke/Program.cs') (Join-Path $work 'Program.cs')
    Copy-Item (Join-Path $root 'global.json') (Join-Path $work 'global.json')
    $consumer = Join-Path $work 'Consumer.csproj'
    (Get-Content -LiteralPath $consumer -Raw).Replace('__PACKAGE_VERSION__', $Version) |
        Set-Content -LiteralPath $consumer -Encoding utf8
    $feed = [Security.SecurityElement]::Escape($OutputDirectory)
    $nugetConfig = Join-Path $work 'NuGet.Config'
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="overlay-local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <auditSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </auditSources>
  <packageSourceMapping>
    <packageSource key="overlay-local"><package pattern="OverlayPDF.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $nugetConfig -Encoding utf8
    $cache = Join-Path $work 'packages'
    Push-Location $work
    try {
        & dotnet restore $consumer --configfile $nugetConfig --packages $cache
        if ($LASTEXITCODE -ne 0) { throw 'Isolated package consumer restore failed.' }
        $assets = Get-Content (Join-Path $work 'obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
        foreach ($package in $packages) {
            $key = "$($package.Id)/$Version"
            if (-not $assets.libraries.Contains($key) -or $assets.libraries[$key].type -ne 'package') {
                throw "Consumer did not resolve the expected NuGet package: $key"
            }
        }
        $inventory = @($assets.libraries.Keys | Sort-Object)
        if (@($inventory | Where-Object { $_ -like 'Newtonsoft.Json/*' -or $_ -like 'OverlayPDF/*' }).Count -gt 0) {
            throw 'Unexpected legacy JSON dependency or CLI assembly in the package consumer graph.'
        }
        ConvertTo-Json -InputObject $inventory | Set-Content -LiteralPath (Join-Path $OutputDirectory 'dependency-inventory.json') -Encoding utf8
        foreach ($id in @('Microsoft.Extensions.Logging', 'Microsoft.Extensions.DependencyInjection')) {
            $resolved = @($inventory | Where-Object { $_ -like "$id/*" })
            if ($resolved.Count -ne 1) {
                throw "Package consumer must resolve exactly one $id implementation; resolved: $($resolved -join ', ')"
            }
            $resolvedVersion = (($resolved[0] -split '/', 2)[1] -split '-', 2)[0]
            if ([version]$resolvedVersion -lt [version]'11.0.0') {
                throw "Package consumer must resolve a .NET 11-compatible $id implementation; resolved: $($resolved[0])"
            }
        }
        & dotnet run --project $consumer -c $Configuration --no-restore -- (Join-Path $OutputDirectory 'consumer-output')
        if ($LASTEXITCODE -ne 0) { throw 'Package consumer smoke test failed.' }
    }
    finally { Pop-Location }

    # Keep the exact corresponding source with local binary artifacts. No push or signing.
    & git archive --format=zip "--output=$(Join-Path $OutputDirectory "OverlayPDF.$Version.source.zip")" $revision
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create corresponding source archive.' }
    $revision | Set-Content -LiteralPath (Join-Path $OutputDirectory 'revision.txt') -Encoding ascii
    Write-Host "Library package validation: PASSED ($Version at $revision)"
    Write-Host "Artifacts: $OutputDirectory"
}
finally {
    if ($null -ne $work -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
    Pop-Location
}
