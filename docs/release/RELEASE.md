# Release candidate procedure

The release builder creates local, unsigned, framework-dependent .NET 11 distribution artifacts on the native x64 host. It does not create Git tags, push packages, or publish a GitHub release. The version in Version.props is the proposed, unpublished 1.0.0 release candidate. An unchanged version string alone does not signify public release approval.

## 1. Validate the committed revision

Use a clean checkout. On Windows:

```powershell
./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeRelease
./scripts/Invoke-WslTests.ps1 -IncludeVisualRegression -IncludeRelease
```

On native Linux:

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -SkipPull -IncludePublish -IncludeVisualRegression -IncludeRelease
```

The release gate includes the same library package validation as -IncludePackages, as well as deterministic packaging-harness checks, tool packing/installation/uninstallation, native archive publishing/extraction, CLI execution and staged checksums. All mandatory restore, audit, format, build, test and coverage checks remain active. The WSL gate exports the exact committed revision into a native Linux checkout.

## 2. Build the candidate

The release gate retains the complete candidate under the validation log directory's release subdirectory. To build just the distribution workflow after normal validation:

```powershell
./scripts/Build-ReleasePackages.ps1
```

Output defaults to artifacts/releases/<version>/<rid>. Use -OutputDirectory to choose a new directory. Existing output directories are not overwritten. Use the proposed 1.0.0 version from Version.props for final-version validation; an explicit -Version remains available for a different local candidate. The builder validates the normalized SemVer, requires clean committed source, passes the same version and revision to the CLI, tool and libraries, and checks that the installed CLI reports the expected version.

Each native candidate contains:

| Artifact | Description |
| --- | --- |
| OverlayPDF.<version>.win-x64.zip or OverlayPDF.<version>.linux-x64.tar.gz | Host-tested framework-dependent executable and dependencies, configuration, schema, examples, documentation and package licenses/notices and SDK-resolved native apphost notices |
| OverlayPDF.Tool.<version>.nupkg | Portable framework-dependent .NET tool, command overlaypdf |
| OverlayPDF.Tool.<version>.third-party.zip | Mirror of the tool package's embedded third-party/ directory; actual runtime dependency metadata, license texts and available upstream notices |
| OverlayPDF.Library / Application / Domain .nupkg and .snupkg | Version-aligned library and symbol packages |
| OverlayPDF.<version>.source.zip | Exact corresponding committed OverlayPDF source |
| library-dependencies.json | Isolated package-consumer dependency inventory |
| LICENSE, LICENSING.md, INSTALL.md, revision.txt | License, installation documentation and source revision |
| release-manifest.json | Artifact names, sizes, SHA-256 hashes, SDK, configuration, source revision, native RID and completed packaging checks |
| SHA256SUMS | SHA-256 of every preceding release file, including the manifest |

The manifest records only the checks actually executed by the release builder; full tests, coverage and visual regression are recorded in the surrounding validation reports. Native archives are not self-contained; install the matching .NET 11 runtime. Only Windows x64 and Linux x64 are validated by this workflow. The portable tool is tested on both hosts; other OS/architecture combinations are not claimed as supported release targets.

## 3. Inspect and assemble the release

Verify all manifest hashes and source revisions, then inspect representative rendered reports and the archive contents. Retain the complete Windows and Linux candidate reports, both with the same version and committed revision. When assembling a single cross-platform release, choose one host's validated portable tool and library package set; include the matching native archive from the other host, its notices and both validation records. Recompute the final distribution manifest and checksums for the selected files. Do not silently mix versions or imply byte-identical builds across different hosts.

Follow the [release review checklist](REVIEW.md) and collect the actual Windows and Linux review evidence before approving the distribution. Do not mix the preview validation artifacts with the proposed final-version candidates.

The collector lists the actual published runtime packages from deps.json, copies their nuspec metadata and available license/notice files, and records the upstream license expression or file reference and repository information. The collector supplements reviewed exact versions with committed upstream license texts where necessary and retains the original package metadata separately. Missing declared or collected license texts and unresolved license metadata fail candidate packaging. The portable tool is packed from a temporary probe and repacked with its dependency notices embedded; the final dependency graph, manifest and embedded notice bytes must match. Native archives include the license and third-party notice text from the SDK-resolved apphost pack and record its package version and source hash. The archive is checked against the collected notice tree. These checks are mechanical completeness checks, not a complete license or source audit; the inventory and release manifest retain pending review status.

## 4. Approval and publication

Before any public release or NuGet publication, review the actual resolved dependencies and all corresponding-source, license and notice obligations (including iText and pdfHTML). Complete the public distribution review, decide on signing/provenance if required, select the exact version, and approve release notes and artifacts. Ensure the source archive and any additional required upstream corresponding source remain available. The [licensing notes](../library/LICENSING.md) and [installation instructions](INSTALL.md) accompany the release.

Review the [proposed release notes](RELEASE_NOTES_1.0.0.md). Do not release the same version with different package contents. Public publication and the v1.0.0 tag are separate, explicitly authorized actions.
