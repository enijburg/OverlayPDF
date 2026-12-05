# OverlayPDF 1.0.0 — proposed release notes

**Status: unpublished candidate.** No release date is assigned until validation, review and publication have been approved.

OverlayPDF is a cross-platform .NET 11 command-line tool and reusable library for generating PDF documents from Markdown, applying stationery to existing PDFs and composing ordered documents.

## Document capabilities

- Markdown to PDF with configurable page formats, margins, typography, table/code styles and trusted custom CSS.
- Branded first-page and continuation-page stationery; standalone Markdown without stationery.
- Document structure, heading numbering, linked table of contents, bookmarks, cross-references and continuous page numbering.
- Native timeline and Mermaid rendering, including flowcharts and supported subsets of sequence, state, class, entity-relationship and Gantt diagrams.
- Fillable approval/signature text fields and optional native unsigned digital signature fields.
- Composition of ordered Markdown and existing PDF inputs, with form-field/destination namespacing and remapped local navigation.
- Descriptive PDF metadata and optional XMP synchronization.
- Read-only template preflight and JSON editor schema, with reusable configurations and examples.

## Integration and distribution

- Typed .NET API through OverlayPdfClient for rendering, stamping, composition and template preflight, with direct creation and dependency injection.
- Version-aligned OverlayPDF.Library, OverlayPDF.Application and OverlayPDF.Domain NuGet packages.
- Framework-dependent Windows x64 ZIP and Linux x64 tar.gz; .NET 11 runtime required.
- Portable OverlayPDF.Tool package, command overlaypdf.
- Local release manifests, SHA-256 checksums, symbols and exact committed OverlayPDF source archives.

## Reliability

The implementation uses cooperative cancellation, staged publication, no-overwrite support, source-generated logging, dependency auditing, and mandatory 95% line / 90% branch coverage gates. The last validated preview implementation (PR #28, commit 0e3ed5c) passed 709 tests on both Windows and Ubuntu 24.04 WSL, with 96.93% line coverage, 92.65%/92.62% branch coverage, successful package-consumer and installed-distribution checks, and successful WSL visual regression.

Those are preview implementation results, not final-version candidate results. Replace this status with actual final revision results before publication.

## Compatibility and limitations

- .NET 11; native release support is validated on Windows x64 and Linux x64 only.
- Rendering is synchronous and file-based. No Native AOT or self-contained deployment is claimed.
- Mermaid support is a native subset, not full Mermaid.js syntax/layout compatibility.
- Composition is page-oriented and does not guarantee general PDF catalog merging, tagged-PDF conformance, preservation of every advanced form/navigation feature, or compatibility with already signed/certified or encrypted source PDFs.
- Digital signature fields are unsigned; signing with certificates or a signing service is not included.
- Template preflight does not certify visual correctness, complete CSS validity, font glyph coverage or PDF conformance.

Review the repository documentation for the exact rendering and compatibility contracts. OverlayPDF is licensed under AGPLv3; iText and its add-ons have separate AGPL/commercial terms. Review the [licensing notes](../library/LICENSING.md), [release review](REVIEW.md) and [installation instructions](INSTALL.md) before redistribution or integration.
