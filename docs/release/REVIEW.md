# v1.0.0 release review

## Current decision

The planned implementation scope is complete. PR #28 was merged on 2026-12-05 as 6e9ca97eae755fccc168f8e9b7e7cc513b6f8662 after both native hosts passed the preview release gates (709 tests, 96.93% line coverage, 92.65% Windows / 92.62% Linux branch coverage). The proposed final version is 1.0.0, not yet published or tagged. The preview validation is not a substitute for validating the final release revision.

## Preliminary license review (not final clearance)

Reviewed declared package versions and the pinned upstream license texts. This is not a claim that the complete restored or distributed dependency graph has been reviewed.

| Component | Preliminary finding | Evidence and remaining work |
| --- | --- | --- |
| OverlayPDF | AGPL-3.0-only package license | [Repository license](../../LICENSE); retain exact corresponding source, license and copyright notices. |
| iText Core and iText Bouncy Castle adapter 9.8.1.1 | AGPL-3.0-or-later / commercial dual licensing | [Pinned core license](https://github.com/itext/itext-dotnet/blob/9.8.1.1/LICENSE.md). Review every actual iText package, associated upstream notices/source and generated PDF metadata. |
| iText pdfHTML 6.3.4 | AGPL-3.0-or-later / commercial dual licensing | [Pinned add-on license](https://github.com/itext/itext-pdfhtml-dotnet/blob/6.3.4/LICENSE.md). Verify actual package and matching source. |
| Markdig 1.6.0 | BSD-2-Clause | [Pinned license](https://github.com/xoofx/markdig/blob/1.6.0/license.txt); reproduce copyright, license conditions and disclaimer. |
| BouncyCastle.Cryptography (adapter requests 2.7.0) | MIT package license; embedded components may carry other notices | [NuGet metadata](https://www.nuget.org/packages/BouncyCastle.Cryptography/2.7.0), [pinned license](https://github.com/bcgit/bc-csharp/blob/release-2.7.0/LICENSE.md). Upstream also identifies its modified Bzip2 component as Apache-2.0. Verify the resolved version and all shipped notices. |
| Microsoft.Extensions and other .NET packages | Generally MIT library package licensing, subject to actual packages and included third-party notices | [.NET licensing information](https://github.com/dotnet/core/blob/main/license-information.md). Inspect every resolved package/version. |
| Native apphosts | SDK-distributed executable components, distinct from NuGet runtime dependency inventory | [.NET asset licensing model](https://github.com/dotnet/runtime/blob/main/docs/project/licensing-assets.md). Inspect host-pack notices and redistribution terms for each platform; framework-dependent does not mean no Microsoft runtime-derived binaries are redistributed. |

The AGPL route is consistent in principle with OverlayPDF's declared license, not a blanket legal approval. Review AGPL sections 1, 4–6 and 13 as applicable to the planned distribution and downstream network-use model. For public object-code downloads, make the required corresponding source for the distributed work available through an appropriate AGPL section 6 mechanism. For a network download approach, source must correspond to the binary and be accessible without additional charge. A source ZIP containing only OverlayPDF is not by itself proof that every required dependency's source obligation is met. Verify exact upstream revisions and build inputs, retain source access and notices, and do not assume a generic link to an upstream default branch satisfies the obligation.

iText's [AGPL guidance](https://itextpdf.com/how-buy/AGPLv3-license) also calls for iText identification, copyright and license information in the resulting PDFs and preservation of the producer line. Review actual standalone, stamped and composed outputs; do not treat successful rendering or structural tests as a license-metadata audit. A commercial iText license does not relicense OverlayPDF. This review is engineering evidence and a checklist, not legal clearance for a particular proprietary integration.

## Final candidate evidence

Run from the clean committed final-version branch:

```powershell
.\scripts\Invoke-Validation.ps1 -IncludePublish -IncludeRelease
.\scripts\Invoke-WslTests.ps1 -IncludeVisualRegression -IncludeRelease
```

Upload or retain the following evidence for the same version and source revision from **both** successful release candidate directories (the release subdirectory under each validation log directory):

- release-manifest.json, SHA256SUMS, revision.txt, library-dependencies.json.
- OverlayPDF.1.0.0.win-x64.zip / OverlayPDF.1.0.0.linux-x64.tar.gz: extract third-party/dependency-inventory.json and all of the corresponding nuspec and notice files in third-party/.
- OverlayPDF.Tool.1.0.0.third-party.zip, which already contains the installed-tool runtime package inventory and collected notices.
- The surrounding validation summaries, and representative generated PDFs for producer/license metadata inspection. Use synthetic example documents rather than confidential customer material.
- License and third-party notice evidence for the native apphost pack used on each host (not necessarily present in deps.json). Identify the exact SDK/runtime pack and retain any applicable notices.

The [evidence export commands](#export-the-review-evidence) below produce a small ZIP containing the candidate manifests and package license inventories/notices without duplicating executable archives.

## Approval checklist

- [x] Feature scope implemented; preview release gate passed on Windows and WSL.
- [ ] Final 1.0.0 candidate validation on Windows and WSL at the same committed revision; 95% line / 90% branch floors and pinned visuals.
- [ ] Inspect release manifests, hashes, installed package identities, archive contents and representative PDFs.
- [ ] Reconcile actual resolved dependency sets for native Windows, native Linux, portable tool and package-only library consumer, including runtime-derived apphost components.
- [ ] Confirm package-by-package license terms, copyright/attribution, embedded third-party notices and corresponding source requirements; retain exact versions and evidence. Resolve any missing files or unknown license metadata.
- [ ] Confirm that generated PDF metadata meets the applicable pinned iText license requirements; do not remove the producer line.
- [ ] Confirm notices and source availability through each selected distribution channel. A separate notice ZIP accompanying a GitHub release may not by itself cover distribution of the tool as a standalone NuGet package.
- [ ] Assemble one reviewed portable package set and both native archives from the same version and revision; retain both validation reports and recompute final release checksums.
- [ ] Explicit owner decision on public GitHub release, package registry publication, signing/provenance and version/tag. No release without approval.

## Export the review evidence

On Windows with PowerShell 7, select the two actual validated release directories (replace the paths below with the directories printed by validation). Only use archives produced by the trusted local build.

```powershell
$windows = 'C:\git\OverlayPDF\artifacts\validation\<windows-run>\release'
$linux = 'C:\git\OverlayPDF\artifacts\wsl-validation\<wsl-run>\validation\<linux-run>\release'
$win = Get-Content (Join-Path $windows 'release-manifest.json') -Raw | ConvertFrom-Json
$lin = Get-Content (Join-Path $linux 'release-manifest.json') -Raw | ConvertFrom-Json
if ($win.version -cne '1.0.0' -or $lin.version -cne $win.version -or
    $lin.revision -cne $win.revision -or $win.nativeRuntimeIdentifier -cne 'win-x64' -or
    $lin.nativeRuntimeIdentifier -cne 'linux-x64') {
    throw 'Release candidates must be the same final version and revision.'
}
$evidence = Join-Path (Get-Location) ('artifacts/review-' + $win.revision.Substring(0, 12))
if (Test-Path $evidence) { throw 'Evidence output already exists.' }
foreach ($candidate in @($windows, $linux)) {
    $manifest = Get-Content (Join-Path $candidate 'release-manifest.json') -Raw | ConvertFrom-Json
    $destination = Join-Path $evidence $manifest.nativeRuntimeIdentifier
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    foreach ($artifact in $manifest.artifacts) {
        $path = Join-Path $candidate $artifact.name
        if ((Get-Item -LiteralPath $path).Length -ne $artifact.bytes -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $artifact.sha256) {
            throw "Artifact integrity check failed: $path"
        }
    }
    foreach ($name in @('release-manifest.json', 'SHA256SUMS', 'revision.txt',
        'library-dependencies.json', 'OverlayPDF.Tool.1.0.0.third-party.zip')) {
        Copy-Item -LiteralPath (Join-Path $candidate $name) -Destination $destination
    }
    if ($manifest.nativeRuntimeIdentifier -eq 'win-x64') {
        $archive = Join-Path $candidate 'OverlayPDF.1.0.0.win-x64.zip'
        $zip = [IO.Compression.ZipFile]::OpenRead($archive)
        try {
            foreach ($entry in $zip.Entries) {
                if ($entry.FullName -notlike 'third-party/*' -or -not $entry.Name) { continue }
                $target = Join-Path $destination $entry.FullName
                New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target)
            }
        }
        finally { $zip.Dispose() }
    }
    else {
        & tar -xzf (Join-Path $candidate 'OverlayPDF.1.0.0.linux-x64.tar.gz') -C $destination ./third-party
        if ($LASTEXITCODE -ne 0) { throw 'Linux notice extraction failed.' }
    }
    if (-not (Test-Path (Join-Path $destination 'third-party/dependency-inventory.json'))) {
        throw 'Missing native dependency inventory.'
    }
}
$reviewZip = $evidence + '.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($evidence, $reviewZip)
Write-Host "Release review evidence: $reviewZip"
```

The commands verify the artifact sizes and hashes recorded in the supplied manifests. They do not authenticate the manifests, execute binaries, alter the candidates, or approve any license. Review apphost notices and sample PDFs separately. No external publication is performed.
