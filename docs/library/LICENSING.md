# OverlayPDF library licensing

OverlayPDF is licensed under GNU Affero General Public License version 3 (AGPL-3.0-only); see the repository's [LICENSE](https://github.com/enijburg/OverlayPDF/blob/main/LICENSE). All three OverlayPDF library packages retain that license. Creating a package does not grant a proprietary or commercial license.

## PDF dependencies

- iText Core 9.8.1.1 and its Bouncy Castle adapter 9.8.1.1 are distributed under iText's AGPL/commercial licensing model. See [the pinned iText source](https://github.com/itext/itext-dotnet/tree/9.8.1.1) and [iText's licensing explanation](https://itextpdf.com/how-buy/AGPLv3-license).
- pdfHTML 6.3.4 is an iText add-on under the same dual-licensing model. See [its pinned source](https://github.com/itext/itext-pdfhtml-dotnet/tree/6.3.4) and [package metadata](https://www.nuget.org/packages/itext.pdfhtml/6.3.4).
- Markdig 1.6.0 uses BSD-2-Clause; see [the pinned license](https://github.com/xoofx/markdig/blob/1.6.0/license.txt).
- The Microsoft.Extensions and cryptographic dependencies retain their respective upstream licenses and notices. No dependency DLL is repackaged into an OverlayPDF library package; NuGet resolves the declared dependency graph.

iText offers commercial licensing for uses that cannot comply with its AGPL conditions. An iText commercial license does not itself change OverlayPDF's license. Do not assume that consuming an AGPL library via NuGet, using dependency injection, or hosting it behind a network endpoint removes copyleft obligations. Review the intended combined application, distribution and network-use model before closed-source or commercial deployments. This is an engineering licensing notice, not legal clearance.

## Release boundary

The local packaging script creates NuGet packages with an SPDX license expression, license text, documentation, a repository commit identifier, symbols, and a separate corresponding-source archive for the exact clean committed revision. It records the actual consumer dependency inventory for subsequent license and vulnerability review. Preserve upstream copyright and license notices and provide corresponding source as required when conveying binaries. The generated source archive covers OverlayPDF's committed source, not a separately verified archive of every transitive dependency's source.

The CLI distribution embeds collected runtime package licenses and notices, including reviewed version-specific upstream supplements. The portable tool contains them in its own package, while the native archive also contains the exact SDK-resolved apphost pack's license and third-party notices. The companion notice ZIP mirrors the tool's embedded notices. These files and their checks do not replace the required source and license review.

Building the unpublished release candidate does not publish to NuGet.org, issue a public release, grant a commercial license, or establish that a specific downstream deployment is license-compliant. Review the resolved transitive dependencies and their license/source/notice obligations before public binary distribution. Do not remove iText producer or license notices from generated PDFs. The upstream [AGPL licensing guidance](https://itextpdf.com/how-buy/AGPLv3-license) also calls for iText copyright and license metadata; confirm the actual generated PDFs and pinned license terms during release review. See [the release review checklist](../release/REVIEW.md) for the corresponding-source and notice obligations of each distribution channel.
