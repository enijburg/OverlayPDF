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

## Packaging correction for the final candidate

The previous final-version review found missing license texts and legacy metadata, a tool notice sidecar not embedded in the NuGet package, and uncollected apphost notices. The corrected workflow:

- Includes the exact [Markdig 1.6.0 license](https://github.com/xoofx/markdig/blob/1.6.0/license.txt) and matching [.NET runtime MIT license](https://github.com/dotnet/runtime/blob/v11.0.0/LICENSE.TXT) (the same license blob was verified at v6.0.2 and v6.0.5). The .NET fallback requires a matching package ID/version, MIT expression and runtime repository.
- Resolves the historical source license for Microsoft.DotNet.PlatformAbstractions 1.1.0 using the [versioned source project](https://github.com/dotnet/core-setup/blob/v1.1.0/src/Microsoft.DotNet.PlatformAbstractions/project.json) and [MIT license](https://github.com/dotnet/core-setup/blob/v1.1.0/LICENSE). Its project description, version and dependency list match the published [NuGet metadata](https://www.nuget.org/packages/Microsoft.DotNet.PlatformAbstractions/1.1.0). The original nuspec remains intact; this does not prove a reproducible binary-to-source mapping.
- Embeds the actual collected runtime notices in OverlayPDF.Tool.nupkg and exports an identical notice sidecar. A temporary probe is not a release artifact.
- Collects the native apphost license and third-party notice from the actual SDK-resolved host pack, not a guessed .NET version. The native archive and exported review evidence contain its exact pack ID/version and source apphost hash.

The committed supplemental texts are under [licenses/](licenses/). Presence checks do not certify legal sufficiency. Review the new inventories on both hosts, including any embedded notices, license terms, upstream source correspondence, and representative generated PDF metadata. Public distribution stays blocked.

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
- Native apphost pack evidence from third-party/native-apphost (license, third-party notices, pack identity and source apphost hash). Review the actual text for each platform.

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

On Windows with PowerShell 7, after both final-version validation runs succeed:

```powershell
.\scripts\Export-ReleaseReview.ps1
```

The exporter selects the most recent matching native Windows and WSL release candidate for the current committed revision and version. It reads only the existing trusted local build artifacts and verifies the artifact sizes and hashes recorded in their manifests. It does not rebuild, install, execute or modify the candidates. Upload the resulting ZIP under artifacts/release-review for the dependency review. It contains both manifests, checksums, library package-consumer inventories, tool notices, extracted native notices and available validation summaries. It does not include executable archives.

For manually selected matching candidates, pass `-WindowsRelease` and `-LinuxRelease` with the paths to their release directories. Use `-OutputFile` to choose a new ZIP path. The current version and exact committed revision must match both manifests. No existing evidence ZIP is overwritten. The exporter assumes trusted locally generated archives, not arbitrary external downloads; it does not authenticate the manifests.

Retain the complete validation reports and representative generated PDF metadata separately. Apphost pack notices now accompany the extracted native evidence. The export is evidence collection, not an approved licensing audit. No external publication is performed.
