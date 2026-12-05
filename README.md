# OverlayPDF

> Cross-platform .NET 11 command-line tool and reusable library for applying branded stationery to existing PDFs and generating styled PDFs from Markdown, with native diagrams, fillable signature fields, bookmarks, and safe publication.

[![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![iText](https://img.shields.io/badge/iText-9.8.1.1-0077C8)](https://itextpdf.com/)
[![Markdig](https://img.shields.io/badge/Markdig-1.6.0-0077C8)](https://github.com/xoofx/markdig)
[![License: AGPL v3](https://img.shields.io/badge/License-AGPL%20v3-blue.svg)](LICENSE)

---

## Table of Contents

- [Overview](#overview)
- [Key Features](#key-features)
- [Getting Started](#getting-started)
  - [Prerequisites](#prerequisites)
  - [Installation](#installation)
  - [Usage](#usage)
  - [Document composition](#document-composition)
  - [Document metadata](#document-metadata)
  - [Cooperative cancellation](#cooperative-cancellation)
- [Use as a .NET library](#use-as-a-net-library)
- [Configuration](#configuration)
  - [Template authoring and validation](#template-authoring-and-validation)
- [Markdown Support](#markdown-support)
  - [Standard Markdown](#standard-markdown)
  - [Placeholders](#placeholders)
  - [Page Breaks](#page-breaks)
  - [Timeline Diagrams](#timeline-diagrams)
  - [Signature Blocks](#signature-blocks)
  - [Mermaid diagrams](#mermaid-diagrams)
  - [Unicode and Special Characters](#unicode-and-special-characters)
  - [Markdown input and rendering limits](#markdown-input-and-rendering-limits)
  - [External resources](#external-resources)
  - [Styling](#styling)
- [Compatibility and limitations](#compatibility-and-limitations)
- [Architecture](#architecture)
- [Development and validation](#development-and-validation)
  - [Validation baseline](#validation-baseline)
  - [Visual PDF regression testing](#visual-pdf-regression-testing)
  - [Linux and WSL validation](#linux-and-wsl-validation)
  - [Library package validation](#library-package-validation)
  - [Release packaging](#release-packaging)
  - [v1.0.0 release preparation](#v100-release-preparation)
  - [Coverage and performance](#coverage-and-performance)
- [Roadmap](#roadmap)
- [Acknowledgements](#acknowledgements)
- [License](#license)
- [Author](#author)

---

## Overview

OverlayPDF applies pre-designed stationery PDFs as page backgrounds, using one template for the first page and another for continuation pages. Existing PDF content and page geometry are preserved rather than flattened or translated. This makes it easy to produce documents with consistent branding such as letterheads, footers, and page borders.

It also generates standalone or branded PDFs from Markdown, with **timeline diagrams**, **signature blocks**, and **Mermaid diagrams**. Rendering runs locally on Windows or Linux without a browser or external diagram-rendering service. Existing destinations are replaced only after successful rendering and validation.

<img width="1024" alt="image" src="https://github.com/user-attachments/assets/02dd36dc-20e8-4608-8fb6-a485e1311682" />

## Key Features

| Feature | Description |
|---|---|
| **Template Overlay** | Apply separate first-page and continuation-page backgrounds to compatible existing PDFs; optionally scale stationery proportionally |
| **Markdown → PDF** | Render `.md` files as styled standalone or branded PDFs |
| **Document Structure** | Generate heading bookmarks and internal destinations; retain existing PDF annotations and forms when stamping |
| **Timeline Diagrams** | Gantt-style timelines with sections, tasks, milestones, and durations |
| **Document composition** | Combine ordered Markdown and PDF inputs with global stationery, page numbers, bookmarks and optional linked TOC |
| **Signature Blocks** | Independently fillable AcroForm text fields and explicitly requested unsigned native signature fields generated from Markdown tables, with deterministic unique names |
| **Mermaid diagrams** | Native SVG flowcharts and supported sequence, state, class, ER and Gantt subsets — no external tools required |
| **Page Numbering** | Configurable alignment (Left / Center / Right) on continuation pages |
| **Multiple Templates** | Define named template configurations in `appsettings.json` |
| **Atomic Publication** | Stage and validate output before replacing the destination; preserve existing output on rendering failure |
| **Cooperative Cancellation** | Ctrl+C cancellation with exit code 130 before publication |
| **Rendering Robustness** | Syntax-aware directives, strict Unicode decoding, bounded local resources and PNG dimensions |
| **Drag & Drop (Windows)** | Create a desktop shortcut and drop files onto it for one-click processing |

---

## Getting Started

### Prerequisites

- Windows or Linux with the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) matching `global.json` (11.0.100, with latest-feature roll-forward).
- Git to clone the repository. A framework-dependent published executable requires the .NET 11 runtime on its target machine.
- Optional: compatible single-page stationery PDFs and local font files. PowerShell 7 is used by development scripts; Python and Poppler are required only for opt-in visual regression tests.

### Installation

Local versioned distribution archives and a .NET tool package can be built with `scripts/Build-ReleasePackages.ps1`. See [release packaging](#release-packaging) and the [installation guide](docs/release/INSTALL.md). Native archives target Windows x64 or Linux x64 and require the .NET 11 runtime; the portable tool uses a compatible .NET SDK for installation. No public binary release or external package feed is implied by these instructions.


```bash
# Clone the repository
git clone https://github.com/enijburg/OverlayPDF.git
cd OverlayPDF

# Build and publish
dotnet publish src/OverlayPDF/OverlayPDF.csproj -c Release --self-contained false -o artifacts/publish
cd artifacts/publish
```

Configure the supplied `appsettings.json` before running with stationery; its template paths are examples. Use absolute template paths appropriate for your operating system. For standalone Markdown, the supplied `no_template` configuration can be used without stationery files.

### Usage

```bash
# Show command-line help
dotnet OverlayPDF.dll --help

# Convert Markdown without a template
dotnet OverlayPDF.dll --no-template "path/to/document.md"

# Overlay a PDF with the default template
dotnet OverlayPDF.dll "path/to/document.pdf"

# Overlay using a named template
dotnet OverlayPDF.dll --template template_1 "path/to/document.pdf"

# Convert Markdown to PDF with a template
dotnet OverlayPDF.dll --template template_1 "path/to/document.md"
```

These commands work on both Windows and Linux from the publish directory. You can also invoke `OverlayPDF.exe` on Windows or `./OverlayPDF` on Linux directly.

By default the output file is created beside the input with suffix `_<template-name>.pdf` (lowercase template name) or `_no-template.pdf`. Single-document rendering accepts exactly one `.md` or `.pdf` input; `--no-template` is only valid for Markdown unless `--compose` is explicitly selected.

```bash
# Explicit output and configuration
dotnet OverlayPDF.dll --config "configs/brand.json" --template corporate --output "output/report.pdf" "report.md"

# Protect an existing destination
dotnet OverlayPDF.dll --no-template --output "report.pdf" --no-overwrite "report.md"

# Discover available templates without rendering
dotnet OverlayPDF.dll --list-templates --config "configs/brand.json"
```

| Option | Behavior |
|---|---|
| `-t`, `--template NAME` | Select a named stationery template |
| `--no-template` | Render Markdown without stationery |
| `-o`, `--output FILE.pdf` | Explicit PDF path, relative to the working directory if not absolute. The parent directory must already exist. |
| `-c`, `--config FILE.json` | Load an explicit JSON configuration instead of the default host configuration |
| `--overwrite` | Replace existing output only after successful rendering and PDF validation (legacy default) |
| `--no-overwrite` | Reject an existing destination, including one created during rendering; exit code 6 |
| `--title`, `--author`, `--subject`, `--keywords` | Override the final document's descriptive metadata. |
| `--metadata-policy` | Select `merge`, `preserve` or `replace`. |
| `--xmp`, `--no-xmp` | Override the optional creation of XMP metadata; neither removes an existing packet. |
| `--property NAME=VALUE` | Add or override a custom document property; repeatable. |
| `--list-templates` | Print configured stationery names and default selection without opening documents or templates. May only be combined with `--config`. |
| `--validate-templates` | Read-only template preflight. Validate all templates or select one using `--template NAME` or `--no-template`; accepts `--config`. |
| `--version` | Print the application version without a source document or configuration. |
| `-h`, `--help` | Show usage |

Value options accept separate arguments or `--option=value` (including short forms). Use `--` before an input filename beginning with a hyphen. Overwrite options are mutually exclusive. Output paths must differ from the input, selected stationery, explicit configuration file and any stylesheet used during Markdown rendering; do not address inputs and destinations through filesystem aliases. Output publication remains staged and cancellation-aware.

| Exit code | Meaning |
|---:|---|
| 0 | Success |
| 1 | Unexpected failure |
| 2 | Invalid arguments |
| 3 | Invalid configuration |
| 4 | Input unavailable |
| 5 | Rendering or processing failure |
| 6 | Output publication failure |
| 130 | Cancellation before publication |

### Document composition

Combine two or more Markdown/PDF inputs in the supplied order, with or without stationery:

```bash
dotnet OverlayPDF.dll --compose --template corporate -o combined.pdf cover.md appendix.pdf agreement.md
dotnet OverlayPDF.dll --compose --no-template --no-overwrite -o combined.pdf first.pdf second.md
```

`--compose` requires an explicit `--output` (or `-o`). Without `--compose`, existing single-document commands are unchanged. Repeating an input intentionally includes a separate copy. Each Markdown source resolves resources from its own original directory and starts on a new page. Markdown heading numbering and cross-references remain source-local. Output paths must differ from every source, the configuration file, stationery and any stylesheet used during generation.

One stationery pair is applied across the complete output: first-page stationery on the first physical page only, continuation stationery thereafter. Generated pages use the selected template dimensions or configured standalone paper format; PDF inputs retain their original geometry. The existing `ExistingPdfTemplateFit` policy still controls compatibility with PDF pages. Generated pages require matching unrotated templates. Continuation content margins apply to Markdown sources that begin after the first physical page. Optional page footers use the complete document's page count and logical numbering offset. Existing printed page numbers are not removed.

Enable a document-wide table of contents through the selected template's existing `MarkdownLayout.Structure` settings:

```json
{
  "MarkdownLayout": {
    "Structure": {
      "GenerateTableOfContents": true,
      "TocPlacement": "Beginning",
      "TocTitle": "Contents",
      "TocPageNumbers": true,
      "TocMinimumHeadingLevel": 1,
      "TocMaximumHeadingLevel": 3
    }
  },
  "AddPageNumbers": true,
  "NumberFirstPage": true,
  "PageNumberFormat": "Page {page} of {total}"
}
```

Composition generates a single front-matter TOC on its own pages, rather than individual Markdown TOCs. Each input filename is a top-level entry; local bookmarks are included according to their source-outline depth. PDF inputs without bookmarks still have a part entry. The entries link to remapped source destinations and optional numbers account for the actual number of TOC pages. The renderer permits at most three numbered passes after the provisional render; unstable pagination or missing links fails publication. Only `Beginning` placement is supported in composition. Per-source `toc` fences are not interpreted, and `TocPageBreakAfter` is implicit.

Ordinary local links and bookmark destinations are remapped to the copied pages, and named destinations and root form-field names receive deterministic `part1_`, `part2_`, … prefixes. The output outline groups source bookmarks under the corresponding filename. AcroForm fields (including unsigned native signature fields) remain independent. Existing URIs are retained; local named links become explicit destinations. Cross-document references between independently authored Markdown inputs are not resolved automatically.

Composition is page-oriented, not lossless catalog merging. It does not preserve every document-level feature (for example embedded attachments, document JavaScript, document-level metadata, logical tag trees, or PDF/A/PDF/UA conformance). Encrypted, signed and certified inputs, XFA/calculation-order forms, field actions/locks, unsupported outline actions and broken/chained local links are rejected rather than silently misdirecting navigation or changing signing semantics. Validate any specialized PDF workflow separately.

All source files remain unchanged. The final destination is published atomically only after successful assembly and validation, with the same overwrite and cooperative cancellation contract as single-document rendering.

### Document metadata

Configure the final document's title, author, subject, keywords and custom properties in the selected template (including `no_template`):

```json
{
  "Metadata": {
    "Policy": "Merge",
    "Title": "Project report",
    "Author": "Engineering",
    "Subject": "Project documentation",
    "Keywords": "report; engineering",
    "WriteXmp": true,
    "CustomProperties": {
      "ProjectCode": "P-42",
      "Classification": "Internal"
    }
  }
}
```

All fields are optional. Without metadata configuration the existing rendering behavior is unchanged, including the PDF library's normal producer, date and XMP handling.

| Policy | Effect |
|---|---|
| `Merge` (default) | Update supplied descriptive fields and custom properties; keep unspecified metadata. |
| `Preserve` | Do not explicitly modify metadata. Cannot be combined with configured values or a request to create XMP. |
| `Replace` | Replace title, author, subject and keywords; remove these four fields when omitted. Other Info properties and unrelated XMP namespaces remain intact. Custom properties are still merged. |

For stamped PDFs these policies apply to the existing document metadata. Generated Markdown documents and composed PDFs use their own final document metadata; composition does not inherit or combine the input documents' metadata.

`WriteXmp` defaults to false. When true, the renderer creates an XMP packet if needed. If XMP already exists, or PDF 2.0 requires it, configured descriptive values are synchronized with the information dictionary irrespective of the creation flag. Title and subject overrides replace the respective localized text properties. Authors and keywords replace their respective arrays rather than retaining stale entries; separate individual authors and keywords with semicolons (commas and vertical bars are also recognized). Custom properties are written to the Info dictionary and, when XMP is available, the explicitly configured custom properties are also written into the OverlayPDF namespace `https://github.com/enijburg/OverlayPDF/ns/metadata/1.0/`. PDF 2.0 viewers use XMP for standard descriptive metadata.

Use at most 64 custom properties. Names must start with an ASCII letter, contain only ASCII letters, digits, hyphens or underscores, and be no longer than 64 characters. Reserved Info keys (including Title, Author, Subject, Keywords, Creator, Producer, CreationDate, ModDate and Trapped) cannot be set as custom properties. Configured values must be non-blank XML-valid strings of at most 4,096 characters.

Override configuration at invocation time:

```bash
dotnet OverlayPDF.dll --no-template -o report.pdf --title "Annual report" --author "Engineering" --xmp --property ProjectCode=P-42 report.md
dotnet OverlayPDF.dll --compose --no-template -o combined.pdf --metadata-policy replace --title "Complete agreement" --property Classification=Internal agreement.md appendix.pdf
```

CLI overrides win over corresponding configured properties; custom properties merge by case-insensitive configuration key. `--no-xmp` disables the request to create a new packet, not existing XMP synchronization or PDF 2.0 requirements. Duplicate metadata arguments and malformed property assignments are rejected.

Metadata is applied within final staged publication, not to the sources or composition intermediates. Existing signed/certified PDF modification restrictions still apply. These controls are descriptive metadata editing, **not metadata sanitization, redaction, anonymization or PDF/A/PDF/UA validation**. Other XMP properties, source-page metadata and attachments are not scrubbed. The library may update producer and modification dates; Preserve does not guarantee byte-for-byte identical metadata.

### Cooperative cancellation

Press Ctrl+C (or Ctrl+Break where supported by the console) to request cancellation. OverlayPDF stops at cooperative checkpoints and returns exit code 130 when cancellation prevents publication. Existing destination files remain unchanged and temporary staging files are cleaned up on normal cancellation, subject to filesystem access. Resource reads, Markdown special blocks, heading processing, page stamping and final publication observe the same cancellation token. Synchronous Markdig, diagram and iText operations may need to finish or unwind before cancellation is observed; cancellation is not a forced interruption. Once the final same-directory rename succeeds, the operation returns success, even if cancellation arrives immediately afterward. A cancellation racing with that rename can therefore still result in a fully published PDF. Forced process termination and SIGTERM are outside this cooperative Ctrl+C contract.

> **Tip:** Create a desktop shortcut to `OverlayPDF.exe` and drag-and-drop PDF or Markdown files onto it for quick processing.

---

## Use as a .NET library

Build and validate the three version-aligned NuGet packages from a clean committed checkout:

```powershell
./scripts/Build-LibraryPackages.ps1 -OutputDirectory artifacts/packages/1.0.0
```

Add the resulting directory as a local NuGet feed, and reference `OverlayPDF.Library` version `1.0.0` from a .NET 11 project. NuGet resolves the Application and Domain packages. No CLI process, generic host or appsettings file is required.

```csharp
using OverlayPDF;
using OverlayPDF.Domain;

var client = OverlayPdfClient.Create(new PdfOverlayOptions
{
    TemplateDirectory = "",
    FirstPageTemplate = "",
    ContinuationPageTemplate = "",
    DefaultFontFamily = "Helvetica"
});

client.GenerateMarkdown(new(
    DocumentInput.Create("report.md"),
    PdfOutput.Create("report.pdf", overwriteExisting: false)));
```

The same client supports stationery stamping, ordered composition and template preflight. Host applications can call `services.AddOverlayPdf(options)` and resolve a transient `OverlayPdfClient`. The library preserves cancellation, typed commands and atomic output publication, and propagates exceptions rather than returning CLI exit codes.

See the [library usage and API contract](docs/library/USAGE.md) and [licensing notes](docs/library/LICENSING.md). Packages retain AGPLv3; do not assume that packaging, a proprietary iText license or dependency injection removes OverlayPDF's own license obligations. The package script validates a fresh package-only consumer and produces a corresponding-source archive; it does not push packages or publish a release.

## Configuration

### Template authoring and validation

The published application includes `overlaypdf.schema.json` beside `appsettings.json`. The default configuration references it through `$schema`, enabling completion and diagnostics in JSON-schema-aware editors. The schema documents canonical property names, supported enum values, nested settings and basic constraints. Runtime validation also checks cross-field rules and local assets.

```powershell
dotnet OverlayPDF.dll --validate-templates --config brand.json
dotnet OverlayPDF.dll --validate-templates --config brand.json --template corporate
dotnet OverlayPDF.dll --validate-templates --config brand.json --no-template
```

Without a selection, preflight checks the default template reference, all configured stationery templates and the standalone configuration (including implicit standalone defaults when absent). With a selection, it checks only that configuration. It rejects unknown template settings and malformed configuration shapes, applies the same binding, validation and explicit-configuration path resolution as rendering, and reports a result per template with usable page geometry in points. Stationery-backed Markdown requires two readable single-page, unrotated PDFs with matching dimensions and usable content margins. Explicit stylesheets must be readable, supported text files and must not contain closing HTML style tags. Explicit font directories must be readable; missing optional conventional `fonts` folders are permitted. Encrypted stationery is rejected by preflight.

The command returns exit code 0 on success, 3 on configuration/asset failures, 2 on invalid arguments, or 130 on cancellation. It does not open a source document, create an output PDF, or modify assets. In all-template mode it reports each failed template rather than stopping at the first one. Existing rendering retains its permissive binding behavior; preflight is opt-in. The schema is an editor aid, not a runtime JSON Schema engine.

A successful preflight establishes configuration and asset readiness, not visual correctness, PDF conformance, font glyph coverage, complete CSS validity or compatibility with every existing PDF. Stamp-only stationery with differing dimensions or rotations may be usable under the stamping rules but does not pass the Markdown preflight. Render a representative document and inspect it before production use.

See the [reusable standalone and branded examples](examples/templates/README.md) for a complete configuration, stylesheet, report and commands for generating sample stationery. Generated PDFs are not committed to the repository.


Edit `appsettings.json` beside the executable to define named template configurations. Set top-level `DefaultTemplate` to select the default. If omitted, the first configured stationery template is selected, excluding the reserved `no_template` section.

With `--config`, the specified file replaces the default appsettings and environment configuration sources; missing or malformed configuration is an error. Relative `TemplateDirectory` and explicit `FontsDirectory` settings resolve against the configuration file's parent directory. For branded Markdown, stationery filenames and relative stylesheets resolve against the template directory, and its implicit `fonts` subdirectory remains the fallback. For standalone Markdown, a relative stylesheet resolves against the explicit configuration file's parent. Without `--config`, existing configuration and path-resolution behavior remains unchanged.

```json
{
  "DefaultTemplate": "template_1",
  "PdfOverlayOptions": {
    "no_template": {
      "DefaultFontFamily": "sans-serif",
      "ContinuationTopMarginPoints": 0,
      "ContinuationBottomMarginPoints": 0,
      "AddPageNumbers": true,
      "PageNumberAlignment": "Right"
    },
    "template_1": {
      "TemplateDirectory": "C:\\Temp\\Templates",
      "FirstPageTemplate": "InitialPageTemplate.pdf",
      "ContinuationPageTemplate": "ContinuationPageTemplate.pdf",
      "DefaultFontFamily": "Arial",
      "FirstPageTopMarginPoints": 0,
      "FirstPageBottomMarginPoints": 0,
      "ContinuationTopMarginPoints": 72,
      "ContinuationBottomMarginPoints": 36,
      "LeftMarginPoints": 60,
      "RightMarginPoints": 60,
      "AddPageNumbers": true,
      "PageNumberAlignment": "Right",
      "ExistingPdfTemplateFit": "RequireMatchingPageGeometry"
    }
  }
}
```

The reserved `no_template` section configures standalone Markdown output (A4 by default), selected by `--no-template`. It may also specify `FontsDirectory` for custom fonts. All margin values are in PDF points (72 points = 1 inch). The following defaults apply when a setting is omitted; the shipped sample configuration overrides some of them.

| Setting | Description | Default |
|---|---|---|
| `TemplateDirectory` | Path to the folder containing template PDFs | — |
| `FirstPageTemplate` | Template PDF applied to page 1 | — |
| `ContinuationPageTemplate` | Template PDF applied to pages 2+ | — |
| `DefaultFontFamily` | CSS font family used for Markdown rendering | `sans-serif` (CLI fallback) |
| `FontsDirectory` | Optional directory of additional fonts (TTF/OTF) | `<TemplateDirectory>/fonts` when a template directory is configured |
| `FirstPageTopMarginPoints` | Top margin on page 1 (in points) | `0` |
| `FirstPageBottomMarginPoints` | Bottom margin on page 1 (in points) | `0` |
| `ContinuationTopMarginPoints` | Top margin on pages 2+ (in points) | `72` |
| `ContinuationBottomMarginPoints` | Bottom margin on pages 2+ (in points) | `36` |
| `LeftMarginPoints` | Left margin for Markdown content (in points) | `60` |
| `RightMarginPoints` | Right margin for Markdown content (in points) | `60` |
| `AddPageNumbers` | Show page numbers on continuation pages | `false` |
| `PageNumberAlignment` | Horizontal position: `Left`, `Center`, or `Right` | `Center` |
| `NumberFirstPage` | Include page 1 when numbering is enabled | `false` |
| `PageNumberStart` | Logical number of the first physical page | `1` |
| `PageNumberFormat` | Printable ASCII format with `{page}` and optional `{total}` (physical page count) | `{page}` |
| `PageNumberFontSizePoints` | Helvetica page-number size | `9` |
| `PageNumberBottomOffsetPoints` | Baseline above the visible bottom edge | `18` |
| `MarkdownLayout` | Optional per-template Markdown layout settings | Legacy appearance |
| `ExistingPdfTemplateFit` | `RequireMatchingPageGeometry` or explicit `ScaleTemplateToFit` | `RequireMatchingPageGeometry` |

Existing PDFs are stamped in place in the staged output rather than flattened into page-sized form objects. Their content, page geometry, annotations, bookmarks and form structures are retained. Top and bottom content margins apply to Markdown only; existing PDF content is never translated or clipped. Use compatible single-page stationery (matching page rotation); opt into proportional stationery scaling if dimensions differ. Signed/certified and encrypted source PDFs are rejected. Adding stationery does not guarantee continued PDF/A or PDF/UA conformance, and enabling page numbers adds new numbers without removing numbering already present in the input.

---

## Markdown Support

When a Markdown file (`.md`) is passed as input, OverlayPDF renders it to PDF with the selected stationery or as a standalone document. The application leverages the [Markdig](https://github.com/xoofx/markdig) library with advanced extensions, plus several custom features.

### Standard Markdown

Common Markdown features are supported through Markdig's advanced extensions, subject to pdfHTML's rendering capabilities:

- **Headings** (`# H1` through `###### H6`)
- **Emphasis** (`*italic*`, `**bold**`, `***bold italic***`)
- **Lists** (ordered and unordered)
- **Links** (`[text](url)`) and **Images** (`![alt](path)`)
- **Code blocks** (fenced with ` ``` ` or indented)
- **Tables** (GitHub-flavored Markdown)
- **Blockquotes** (`> quote`)
- **Horizontal rules** (`---`, `***`, `___`)

### Placeholders

Text placeholders are replaced automatically during PDF generation, except inside literal code and raw HTML blocks. Ordinary fenced and indented code blocks, inline code and unclosed fences are preserved rather than interpreted as directives:

| Placeholder | Replaced With |
|---|---|
| `[Date]` | Current date in short date format |

```markdown
Document generated on [Date]
```

### Page Breaks

Insert a manual page break by placing four or more hyphens on a line by themselves, outside literal code and raw HTML blocks:

```markdown
Content on page 1

----

Content on page 2
```

### Timeline Diagrams

Create visual Gantt-style timelines using fenced code blocks with the `timeline` language identifier:

````markdown
```timeline
title Project Timeline
section Planning
Requirements gathering :p1, 2025-01-01, 5d
Design phase :p2, 2025-01-06, 7d
section Development
Backend development :d1, 2025-01-13, 14d
Frontend development :d2, 2025-01-20, 10d
section Testing
QA Testing :t1, 2025-01-30, 5d
Launch :milestone, 2025-02-04, m
```
````

![Timeline diagram example](https://github.com/user-attachments/assets/3800f23f-8794-45f2-9922-7de460a3dc1b)

**Syntax Reference**

| Element | Format | Example |
|---|---|---|
| Title | `title <text>` | `title Project Timeline` |
| Section | `section <text>` | `section Planning` |
| Task | `Label :id, start-date, duration` | `Design :p2, 2025-01-06, 7d` |
| Milestone | `Label :id, date, m` | `Launch :m1, 2025-02-04, m` |

Supported duration units: `d` (days, e.g. `5d`, `0.5d`), `h` (hours, e.g. `8h`), `m` (milestone). Ordinary task durations must be positive, finite and have a representable end date. A missing duration defaults to one day; malformed task rows are skipped without invalidating the rest of the diagram. Long timelines scale to the available chart width.

### Signature Blocks

Create fillable signature forms using fenced code blocks with the `signatures` language identifier:

````markdown
```signatures
## Approval Signatures

| Field         | Project Manager  | Director |
|---------------|------------------|----------|
| **Name**      |                  |          |
| **Signature** |                  |          |
| **Date**      |                  |          |

---

## Client Signatures

| Field         | Client Representative | Witness |
|---------------|-----------------------|---------|
| **Name**      | John Smith            |         |
| **Signature** |                       |         |
| **Date**      | 2025-01-15            |         |
```
````

![Signature block example](https://github.com/user-attachments/assets/abe7c3e6-fb93-4c8b-bd96-8e19f7816a46)

**Syntax Reference**

- Use `##` or `###` headings to create section titles.
- Use Markdown tables with at least two columns:
  - **First column** — field names (typically in **bold**).
  - **Remaining columns** — one per signatory (column headers become labels).
- Empty cells (or cells containing only `...` / whitespace) become **fillable AcroForm fields**.
- Pre-filled values remain as static text.
- The original `signatures` fence creates fillable PDF text fields, not cryptographic digital signatures. Repeated generated field names are given deterministic suffixes so separate fields remain independently editable.
- Separate multiple signature sections with `---`.

For certificate-signing workflows, use the same table syntax in a separate `digital-signatures` fence:

~~~~markdown
```digital-signatures
## Approval

| Field | Reviewer | Director |
| --- | --- | --- |
| Name | ... | ... |
| Signature | ... | ... |
| Date | ... | ... |
```
~~~~

Blank or placeholder cells on rows named exactly `Signature` or `Digital Signature` (case-insensitive) become unsigned native PDF signature fields. Other blank cells remain text fields. Filled values remain static text. Malformed digital-signatures tables and data rows with a different column count from the header are rejected; use leading and trailing pipes to represent empty cells. The original `signatures` fence is unchanged, so both modes can coexist in one document.

Customize the unsigned widgets inside the selected template's `MarkdownLayout` section:

```json
{
  "DigitalSignatures": {
    "WidthPercent": 98,
    "HeightPoints": 75,
    "BorderWidthPoints": 1,
    "BorderColor": "#777777",
    "BackgroundColor": "#F8F8F8"
  }
}
```

Defaults are shown except `BackgroundColor`, which is transparent when omitted. Width is relative to the available table cell; final widget geometry follows the actual PDF layout. Border width zero hides the border. Native field names use the existing naming convention with dots replaced by underscores and the same per-document uniqueness registry. Signing takes place in an external signing application after PDF generation and stationery application. OverlayPDF creates unsigned fields only and does not provide certificate handling, signing or signature verification. See [digital signature fields](docs/DIGITAL_SIGNATURES.md).

### Mermaid diagrams

Create diagrams using fenced code blocks with the `mermaid` language identifier. Flowcharts and supported subsets of sequence, state, class, entity-relationship and Gantt diagrams are rendered natively to SVG — **no external tools required**. This is a bounded native subset, not the complete JavaScript Mermaid engine. Unsupported diagram types or extended syntax fall back to escaped preformatted source, with a warning. Legacy flowchart behavior is unchanged.

#### Flowcharts

````markdown
```mermaid
flowchart LR
    A[Source] --> B[Conversion]
    B --> C[Validation]
    C --> D[Destination]
    D --> E[Finalizers]

    style A fill:#4A90D9,color:#fff
    style B fill:#F5A623,color:#fff
    style C fill:#7B68EE,color:#fff
    style D fill:#50C878,color:#fff
    style E fill:#CD5C5C,color:#fff
```
````

**Syntax Reference**

| Element | Syntax | Example |
|---|---|---|
| Direction | `flowchart LR` / `TD` / `TB` / `RL` / `BT` | `flowchart LR` |
| Rectangle | `[text]` | `A[Source]` |
| Rounded | `(text)` | `B(Process)` |
| Diamond | `{text}` | `C{Decision}` |
| Stadium | `([text])` | `D([Terminal])` |
| Circle | `((text))` | `E((Hub))` |
| Solid arrow | `-->` | `A --> B` |
| Dashed arrow | `-.->` | `A -.-> B` |
| Thick arrow | `==>` | `A ==> B` |
| Edge label | <code>-->\|label\|</code> | <code>A -->\|yes\|B</code> |
| Styling | `style NodeId fill:#hex,color:#hex` | `style A fill:#4A90D9,color:#fff` |
| Subgraph | `subgraph Title ... end` | Group related nodes |

#### Extended native diagram types

| Header | Supported syntax |
| --- | --- |
| `sequenceDiagram` | `participant` / `actor` with optional `as` aliases, implicit participants, `autonumber`, solid/dashed messages (`->`, `-->`, `->>`, `-->>`), self-messages and left/right/over notes. |
| `stateDiagram` / `stateDiagram-v2` | Flat states, `state "Label" as ID`, `state ID`, `ID: Description`, start/end `[*]`, labelled transitions and self-transitions. |
| `classDiagram` | Class declarations, multiline member blocks, `Class: member`, labelled association/dependency/inheritance/realization/composition/aggregation relationships, optional quoted multiplicities. |
| `erDiagram` | Entity declarations and multiline attributes (`type name`, optional PK/FK/UK and quoted comments), identifying/non-identifying relationships and cardinalities. Cardinalities use numeric multiplicity labels rather than crow's-foot glyphs. |
| `gantt` | ISO dates, integer day/week durations, explicit end dates, optional task IDs, dependencies on an earlier named task, sections, title, zero-duration milestones and status labels (done, active, crit, milestone). |

State, class and ER diagrams support `direction TD`, `TB`, `BT`, `LR` and `RL`. Their simple deterministic layout arranges nodes along an axis and routes relationships through separate orthogonal lanes. It is not a full graph-layout engine; layout is intended for compact diagrams, and crossings can occur. Class members containing parentheses are grouped into a method compartment. Sequence participants must be declared before messages or notes; use implicit participants when declarations are unnecessary. Gantt dates use `YYYY-MM-DD`, with optional axis formats `%Y-%m-%d`, `%b %d` or `%m/%d`. Dependencies must refer to an earlier task. Durations use whole days (`3d`) or weeks (`2w`); milestones require a zero-day duration (`0d`).

~~~~markdown
```mermaid
sequenceDiagram
    actor U as User
    participant S as Service
    U->>S: Request
    S-->>U: Response
```

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Approved : approve
    Approved --> [*]
```

```mermaid
classDiagram
    class Customer {
        +string Name
        +placeOrder()
    }
    Customer "1" --> "*" Order : places
```

```mermaid
erDiagram
    CUSTOMER ||--o{ ORDER : places
    CUSTOMER {
        int id PK
        string name
    }
```

```mermaid
gantt
    title Delivery
    dateFormat YYYY-MM-DD
    section Planning
    Prepare :done, prepare, 2025-01-01, 2d
    section Execution
    Build :active, build, after prepare, 5d
    Release :milestone, release, after build, 0d
```
~~~~

#### Configuration and limits

Configure the extended diagrams inside the selected template's `MarkdownLayout`:

```json
{
  "Mermaid": {
    "MaximumWidthPixels": 960,
    "MaximumHeightPixels": 1100,
    "FontSizePixels": 13,
    "NodeFillColor": "#eef3f8",
    "StrokeColor": "#425466",
    "TextColor": "#223344",
    "AccentColor": "#3478ba"
  }
}
```

All settings are optional. `BackgroundColor` may be a three- or six-digit hexadecimal colour; omit it for transparency. Maximum dimensions must be 100–4000 CSS pixels and font size 8–24 pixels. Aspect ratio is retained while shrinking to the configured limits; if labels would become smaller than six CSS pixels, split the diagram or increase the bounds. Final physical scale also depends on the PDF page layout. Legacy flowchart style and geometry are intentionally unchanged.

Extended diagrams accept ASCII identifiers consisting of letters, digits and underscores (beginning with a letter or underscore), plain labels, and full-line `%%` comments. They are limited to 65,536 characters, 256 source lines, 512 characters per line and 160 characters per label. Sequence diagrams allow up to 12 participants and 64 messages/notes; relationship diagrams allow 18 nodes, 36 relationships and 24 members per node; Gantt diagrams allow 40 tasks. Supported input is rendered entirely or returned as escaped source, rather than silently dropping unsupported statements. Diagnostics identify the diagram kind and, for statement errors, the original line number without logging the document text. Initialization directives, JavaScript interactions, embedded HTML, nested state machines, sequence activation/control fragments, namespaces, advanced Mermaid themes, additional diagram types and other syntax outside the documented subset are not interpreted. The separate `timeline` directive is unchanged.

### Unicode and Special Characters

Unicode characters are retained in the Markdown source, including supplementary-plane characters, mathematical symbols, arrows, currencies, code examples and URLs. Glyph rendering depends on available fonts; configure `FontsDirectory` with suitable Unicode fonts when the standard PDF fonts do not contain the required glyphs. No global replacement with ASCII or UTF-16 surrogate entities is performed.

### Markdown input and rendering limits

Markdown source files are limited to 32 MiB before decoding. UTF-8 (with or without BOM), UTF-16 LE/BE with BOM, and UTF-32 LE/BE with BOM are supported. Invalid encoded text is rejected instead of silently substituting replacement characters. The byte limit is not a bound on total renderer memory or PDF output size.

Custom `signatures`, `digital-signatures`, `timeline` and `mermaid` directives are interpreted only in complete, top-level fenced blocks with a matching language identifier and no extra arguments. Backtick and tilde fences are supported. Other fences and literal code examples remain unchanged except for line-ending normalization. Signature field names retain their existing naming convention; repeated generated names receive deterministic suffixes (`_2`, `_3`, …) to keep fields independently fillable.

### External resources

Embedded images and CSS may read regular local files within the input Markdown document directory and its subdirectories. Network URLs, UNC paths, directory escapes and symbolic links/reparse points in that root are rejected. Each retrieved file is limited to 16 MiB and cumulative retrieved files to 64 MiB per render. Missing, unreadable and policy-denied resources prevent output publication, even when the converter catches a retrieval exception. Locally retrieved PNG data must contain a valid basic IHDR header with positive dimensions and at most 40,000,000 pixels. This check is not a full PNG decoder or a decoded-pixel limit for every image format. Existing output remains untouched when rendering fails. Ordinary hyperlinks are not fetched. Inline data URLs are handled separately by pdfHTML and are not covered by these external-file limits. This is a resource-access guard, not a sandbox for hostile files or concurrently modified directories.

### Styling

Per-template `MarkdownLayout` settings override the legacy defaults. For example, inside `PdfOverlayOptions.no_template` (or any named template):

```json
{
  "DefaultFontFamily": "Helvetica",
  "MarkdownLayout": {
    "PageFormat": "Letter",
    "Landscape": true,
    "BodyFontSizePoints": 12,
    "BodyLineHeight": 1.5,
    "BodyColor": "#263447",
    "Heading1": { "FontSizePoints": 26, "Color": "#174A70" },
    "Heading2": { "FontSizePoints": 18, "MarginTopPixels": 20 },
    "NumberHeadings": true,
    "TableFontSizePoints": 10,
    "TableCellPaddingPixels": 6,
    "TableHeaderColor": "#DFEAF0",
    "StripeTableRows": true,
    "TableEvenRowColor": "#F2F5F7",
    "CodeFontSizePoints": 9,
    "CodeBackgroundColor": "#F5F5F5"
  },
  "AddPageNumbers": true,
  "NumberFirstPage": true,
  "PageNumberStart": 1,
  "PageNumberFormat": "Page {page} of {total}",
  "PageNumberFontSizePoints": 10,
  "PageNumberBottomOffsetPoints": 20
}
```

- Paper formats: A4, A3, Letter, Legal and Custom. Custom requires positive finite `CustomWidthPoints` and `CustomHeightPoints`. Portrait (default) uses the shorter side as width; Landscape reverses that. These dimensions apply **only to standalone Markdown**; branded Markdown uses the actual stationery geometry and existing PDFs retain their page geometry.
- Margins remain the existing per-template point settings. Font sizes are points, heading spacing and table padding/borders are CSS pixels. Colours are three- or six-digit hexadecimal values. Omitted background colours retain the translucent defaults.
- `Heading1`–`Heading3` override existing styles; optional `Heading4`–`Heading6` use the heading style settings `FontSizePoints`, `Color`, `MarginTopPixels`, and `MarginBottomPixels`. Numbering applies to top-level Markdown headings and their bookmarks, without changing existing anchor IDs; skipped levels have zero components (e.g. 1.0.1).
- Tables support `TableHeaderBorderColor`, `TableHeaderBorderWidthPixels`, `TableCellBorderColor`, `TableCellBorderWidthPixels`, header/alternate-row colours, and opt-in alternating row classes. Code supports `CodeFontFamily`, `CodeFontSizePoints`, `CodeBackgroundColor`, `CodeBorderColor`, and `CodeBorderWidthPixels`.
- Optional `StylesheetPath` loads trusted, bounded local CSS after built-in styles. Relative paths resolve against the configured template directory, or executable directory without stationery. CSS resource URLs remain relative to the Markdown source directory and subject to the existing resource-retrieval policy. Keep page geometry and margins in the typed settings; custom CSS is subject to pdfHTML capabilities and may override built-in styles. Missing, invalidly encoded or HTML-style-element-containing stylesheets fail rendering rather than replacing an existing PDF. Unsupported CSS syntax or properties may be ignored by pdfHTML.
- Page-number formatting applies to all renderer paths and continues to use document-scoped Helvetica. The first page is excluded unless explicitly enabled; `{total}` always means the physical page count.

### Generated table of contents and cross-references

All document structure features are opt-in per named template (including `no_template`). For example, inside its `MarkdownLayout` section:

```json
{
  "NumberHeadings": true,
  "Structure": {
    "GenerateTableOfContents": true,
    "TocTitle": "Table of contents",
    "TocMinimumHeadingLevel": 2,
    "TocMaximumHeadingLevel": 4,
    "TocPlacement": "AfterFirstHeading",
    "TocPageNumbers": true,
    "TocPageBreakAfter": true,
    "EnableCrossReferences": true
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `GenerateTableOfContents` | `false` | Generate visible, clickable entries for top-level Markdown headings in the selected level range. |
| `TocMinimumHeadingLevel` | `1` | First included heading level (1–6). |
| `TocMaximumHeadingLevel` | `3` | Last included heading level (1–6). |
| `TocTitle` | `Contents` | Visible title; not numbered and not added to the PDF outline. |
| `TocPlacement` | `Beginning` | `Beginning`, `AfterFirstHeading`, or `Placeholder`. |
| `TocPageNumbers` | `false` | Display logical page numbers (the same start offset as `PageNumberStart`), even if page footers are disabled. |
| `TocPageBreakAfter` | `false` | Insert a page break after the table of contents. |
| `EnableCrossReferences` | `false` | Resolve explicit `xref:` Markdown links to the referenced heading's title. |

The headings are the same top-level headings used by the PDF bookmarks. Their identifiers remain the original Markdig GitHub-style identifiers even when `NumberHeadings` adds section numbers. A table of contents with no qualifying headings is omitted. For `Placeholder` placement, insert exactly one complete, empty top-level fence:

~~~~markdown
# Cover

```toc
```

## Introduction

See [reference](xref:architecture) for details.

## Architecture
~~~~

With cross-references enabled, `[reference](xref:architecture)` displays the actual heading title (including its configured heading number) and links to `#architecture`. The author-provided label is replaced. Ordinary `[label](#architecture)` links continue to work unchanged. IDs are matched exactly, including Markdig's suffixes for duplicate heading text. References inside headings, unknown reference IDs and ambiguous explicit heading IDs are rejected before publication. Literal code and raw HTML blocks are not interpreted as cross-reference directives.

Page numbers come from the generated PDF's actual heading destinations, not estimated Markdown lengths. When enabled, the renderer reserves a page-number column, renders a provisional content PDF, then re-renders with resolved logical page numbers. It checks the resulting destinations and permits up to three numbered passes; unresolved or unstable destinations fail rendering rather than publishing inaccurate numbers. Only the final content PDF is decorated with stationery, page footers and bookmarks. Existing PDFs are not modified by these Markdown-only structure settings.

### Default styling

Default styling applied to Markdown-generated PDFs:

| Element | Style |
|---|---|
| Body text | 11pt, configurable font family |
| H1 | 22pt bold |
| H2 | 16pt bold |
| H3 | 13pt bold |
| Tables | Borders, zebra-striped rows, padded cells |
| Code blocks | Monospace font with background color |
| Line height | 1.45 for improved readability |

---

## Compatibility and limitations

- Unicode glyph coverage depends on the configured fonts, including supplementary characters.
- Signed/certified or encrypted source PDFs are deliberately rejected. Existing PDF/A and PDF/UA conformance is not guaranteed after stamping.
- Stationery and source page rotations must match; mixed sizes require the explicit scaling policy. Markdown uses unrotated first and continuation templates with matching dimensions.
- External resource filtering is enforced at the pdfHTML resource-retrieval boundary. It is not a general execution sandbox or comprehensive decoded-memory budget.
- Custom directives require complete, top-level fences; other Markdown syntax and unsupported diagram types are subject to the parser and renderer limitations.
- Ctrl+C cancellation is cooperative. Synchronous library work may need to finish or unwind; forced termination is outside the publication guarantee.

---

## Architecture

OverlayPDF uses a small domain model and two application vertical slices (Markdown generation and existing-PDF stamping). The executable is the CLI composition root; iText, Markdig, filesystem publication and PDF-specific configuration are owned by Infrastructure. Domain and Application have no third-party package dependencies.

| Project | Responsibility |
|---|---|
| `src/OverlayPDF` | CLI, configuration and composition root |
| `src/OverlayPDF.Domain` | Validated document, stationery and page-layout values |
| `src/OverlayPDF.Application` | GenerateMarkdownPdf and StampExistingPdf vertical slices, commands, handlers and rendering ports |
| `src/OverlayPDF.Infrastructure` | Markdown/PDF rendering, diagrams, resource retrieval and atomic publication |
| `tests/OverlayPDF.Tests` | Feature-owned MSTest tests, integration regressions and architecture guards |

The same cancellation token flows from the CLI through the application handlers to the rendering adapters. The test project follows the application vertical slices, with separate domain, CLI, architecture and genuinely shared test support.

See [architecture and dependency rules](docs/engineering/ARCHITECTURE.md) for the assembly graph, value objects and compatibility decisions.

## Development and validation

The repository uses .NET SDK 11.0.100, C# 15, SDK analyzers, central NuGet package management, MSTest.Sdk 4.5.3 and Microsoft.Testing.Platform. Warnings are treated as errors, and validation includes restore, transitive dependency vulnerability audit, formatting, build, tests, coverage and diff checks. Selected switches add publication, WSL and visual regression checks. Source-generated structured logging is enforced through CA1848 and CA1873; CA2016 enforces production cancellation-token forwarding.

```powershell
pwsh ./scripts/Invoke-Validation.ps1
pwsh ./scripts/Invoke-Validation.ps1 -SkipPull -ApplyFormat
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish
```

See [engineering standards](docs/engineering/CODE_STANDARDS.md) and [repository instructions](AGENTS.md). Enable the optional local hook using `git config --local core.hooksPath .githooks`.

### Validation baseline

Latest validated implementation: [PR #28](https://github.com/enijburg/OverlayPDF/pull/28), commit [0e3ed5c](https://github.com/enijburg/OverlayPDF/commit/0e3ed5c5edaf45c55f2c21918980cbd51901b5a5), merged into main on 2026-12-05 as `6e9ca97`. These results used version `1.0.0-preview.1`; validation of the final-version candidate is still pending. These are recorded validation results for the implementation, not live CI badges.

| Check | Windows | Ubuntu 24.04 WSL | Required |
|---|---:|---:|---:|
| Tests passed | 709/709 | 709/709 | All |
| Failed tests | 0 | 0 | 0 |
| Line coverage | 96.93% | 96.93% | 95% |
| Branch coverage | 92.65% | 92.62% | 90% |
| Validation gates | 13/13 | 14/14 | All selected |
| Publish | Passed | Passed | When selected |
| Release packaging and installed consumer smoke tests | Passed | Passed | When selected |
| Visual regression | Not requested | Passed | All when selected |

The WSL visual regression gate passed against the unchanged pinned reference. Native Windows visual regression was not run for this baseline. The visual suite does not replace structural PDF tests or independent human review.

### Visual PDF regression testing

The opt-in visual gate builds a pinned, previously validated reference revision and the current committed revision in separate temporary directories. Both render the same synthetic documents through the published CLI and Poppler on the same host. It compares all pages at 144 DPI using exact RGB pixels, without tolerance, resizing or automatically accepting new output.

Prerequisites: Python 3.10+ (`python` on Windows, `python3` on Linux), Poppler's `pdftoppm` on PATH, Git with the reference commit present, and the repository's .NET SDK. On Ubuntu/WSL install missing test tools with `sudo apt-get install python3 poppler-utils`. Windows users can install Poppler separately or execute the visual gate in WSL only.

```powershell
# Native Windows: quality gates plus visual regression
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeVisualRegression

# Native Windows and isolated WSL: requires Python and Poppler on both hosts
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl -IncludeVisualRegression

# WSL only: no Windows Python or Poppler dependency
pwsh ./scripts/Invoke-WslTests.ps1 -IncludeVisualRegression
```

For a standalone comparison, run `python scripts/visual-regression/verify.py` (use `python3` on Linux). Reports retain reference PDFs and PNGs, candidate PDFs and PNGs, magenta difference images for equal-size changed pages, and `index.html` / `summary.json` under `artifacts/visual-regression` or the current validation directory. Review the initial reference images before accepting the baseline; do not re-pin the reference merely to make a failing comparison pass. A missing renderer, reference revision, page, or changed dimension/pixel fails the opt-in gate. The default .NET validation remains independent of these test-only tools.

See [visual regression workflow](docs/engineering/VISUAL_REGRESSION.md) for scenario coverage, reference review and limitations.

### Linux and WSL validation

On Windows with WSL, install Git, PowerShell 7 and the .NET SDK specified in `global.json` inside the Linux distribution. Run the combined validation from a clean working tree:

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl
# Or execute only the Linux validation:
pwsh ./scripts/Invoke-WslTests.ps1 -Distribution Ubuntu-24.04
# For a nonstandard WSL mount:
pwsh ./scripts/Invoke-WslTests.ps1 -Distribution Ubuntu-24.04 -RepositoryPath /mnt/g/OverlayPDF
```

The wrapper validates the exact Windows Git revision in a temporary native Linux filesystem checkout created from a local Git bundle. No GitHub authentication or remote clone is needed; NuGet restore still needs the configured package sources. Windows and Linux never share build intermediates. Linux runs the same mandatory coverage and security gates, including publication. The wrapper rejects a dirty working tree and does not change Windows source files. Linux reports are copied to `artifacts/wsl-validation`; the temporary checkout and bundle are removed after the run. Published files copied back to Windows are validation artifacts, not Linux deployment packages.

For a native Linux checkout, use `pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish` directly. Linux coverage and portability require local verification; they are not inferred from Windows results.

### Library package validation

From a clean committed checkout, include the optional package gate when changing the API or packaging:

```powershell
./scripts/Invoke-Validation.ps1 -IncludePublish -IncludePackages
./scripts/Invoke-WslTests.ps1 -IncludeVisualRegression -IncludePackages
```

The gate packages the three library assemblies, inspects manifests and contents, restores and runs a separate .NET 11 package-only consumer, records its dependency inventory and archives the exact committed source. It uses an isolated NuGet cache and requires access to the configured public dependency source. Package artifacts and consumer output are retained beneath the validation report. No public publication is performed. Ordinary validation retains the existing test and coverage gates without an obligatory package restore.

### Release packaging

Build a complete local release candidate on each native x64 host using the shared default version in `Version.props` (currently the unpublished `1.0.0` candidate):

```powershell
./scripts/Build-ReleasePackages.ps1
```

The output defaults to `artifacts/releases/<version>/<rid>` and must not already exist. An explicit `-Version` overrides the build and package version for that invocation. The candidate contains a Windows ZIP or Linux tar.gz, a portable `OverlayPDF.Tool` NuGet package, the three library and symbol packages, corresponding committed source, dependency inventory and available notices, a release manifest and SHA-256 checksums. The builder executes both the extracted native apphost and an independently installed tool, reuses library package validation, and publishes the local candidate directory only after successful checks. See the [release procedure](docs/release/RELEASE.md).

Run the full gate on both hosts before approving a release packaging change:

```powershell
./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeRelease
./scripts/Invoke-WslTests.ps1 -IncludeVisualRegression -IncludeRelease
```

`-IncludeRelease` includes the library package checks; it does not duplicate them if `-IncludePackages` is also present. The existing validation floors are unchanged. The Windows and Linux reports contain separate native release sets for the same committed revision. Neither hashes nor the collected notices establish authenticity or complete license compliance. Review both reports and the resolved dependency licensing before external publication.

### v1.0.0 release preparation

The planned feature scope is complete. This branch proposes `1.0.0` as the first stable version, but it does not create a release or make packages public. See the [proposed release notes](docs/release/RELEASE_NOTES_1.0.0.md) and [release review](docs/release/REVIEW.md).

Build and validate the final-version candidate on both native hosts before approving publication. The dependency review must use the generated artifact inventories rather than inferred package versions. The existing release packaging workflow retains the corresponding committed OverlayPDF source and available notices, but a separate review of upstream corresponding source, .NET apphost notices, the PDF producer/license metadata and the chosen distribution channels remains required.

### Coverage and performance

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish
# Optionally require stricter coverage than the mandatory floors:
pwsh ./scripts/Invoke-Validation.ps1 -MinimumLineCoverage 96 -MinimumBranchCoverage 91
pwsh ./scripts/Measure-Performance.ps1 -SectionCounts 1,10,100 -Iterations 5 -ProfileIterations 2
```

Coverage includes all four production assemblies and excludes only SDK-generated regex implementation source files; authored code remains in scope. Validation fails if any production assembly is missing from the report. Every validation run collects coverage and enforces at least 95% line and 90% branch coverage; a missing report or branch metric fails validation. Threshold parameters may raise but cannot lower these floors. `-IncludeCoverage` remains accepted for compatibility but is no longer necessary. The performance harness requires Python 3.10+ and the .NET SDK (no Poppler or external profiler required). It publishes into an isolated artifact directory and runs fresh CLI processes for help/startup, standalone Markdown, branded Markdown, existing-PDF stamping and rich Markdown. Timing samples have profiling disabled; separate opt-in profiling samples report phase durations, process-wide managed allocations, GC collection counts and validated output page counts. Section counts are requested fixture sizes; observed pages and derived throughput are reported separately.

```powershell
# Quick end-to-end smoke measurement across all profiles
pwsh ./scripts/Measure-Performance.ps1 -SectionCounts 1 -Iterations 1 -ProfileIterations 1

# Repeatable baseline with a larger timing sample
pwsh ./scripts/Measure-Performance.ps1 -SectionCounts 1,10,100 -Iterations 20 -ProfileIterations 3

# Profile only, for investigation of a selected workload
pwsh ./scripts/Measure-Performance.ps1 -Profiles Markdown,Stationery -SectionCounts 100 -Mode Profile
```

Reports include JSON, CSV, raw profiles, logs, fixture hashes and revision/SDK information under `artifacts/performance`. Use `-Baseline PATH` with matching settings and host metadata to compare a previous successful report. The optional profiler is enabled only with `OVERLAYPDF_PROFILE=1`; it writes a single JSON record to stderr after the command completes. Inclusive phase allocations are not additive or peak memory measurements. No machine-dependent performance threshold is enforced. The first two Windows baseline runs on the same revision covered 13 scenarios, with 260 timing and 39 profiling samples per run. Median wall-clock variation reached approximately 14% even without source changes, while non-startup managed allocations varied by less than 0.7%. The subsequent page-rendering optimization passed all mandatory gates and saved approximately 6 MiB of cumulative managed allocations per ordinary 100-page fixture. The incremental control is the validated PR #17 revision; its initialization profiling isolated approximately 21.02 MiB of cumulative managed allocations per Markdown conversion within standard-font registration. See [performance profiling workflow](docs/engineering/PERFORMANCE.md) for the recorded baseline and comparison methodology.

## Roadmap

Completed milestones and planned engineering work:

| Milestone | Status |
|---|---|
| .NET 11 migration, architecture and test vertical slices | Complete ([PR #11](https://github.com/enijburg/OverlayPDF/pull/11)) |
| Cooperative cancellation | Complete ([PR #12](https://github.com/enijburg/OverlayPDF/pull/12)) |
| Pinned-reference visual regression | Complete ([PR #13](https://github.com/enijburg/OverlayPDF/pull/13)) |
| Rendering robustness | Complete ([PR #14](https://github.com/enijburg/OverlayPDF/pull/14)) |
| Performance profiling and repeatable throughput benchmarks | Complete ([PR #15](https://github.com/enijburg/OverlayPDF/pull/15)); Windows baseline and repeatability check passed |
| Page-rendering optimization | Complete ([PR #16](https://github.com/enijburg/OverlayPDF/pull/16)); about 6 MiB less cumulative managed allocation for ordinary 100-page workloads, unchanged reference visuals |
| PDF initialization profiling | Complete ([PR #17](https://github.com/enijburg/OverlayPDF/pull/17)); standard-font registration isolated as the dominant preparation allocation cost |
| Standard-font program reuse | Complete ([PR #18](https://github.com/enijburg/OverlayPDF/pull/18)); 364 tests and 8 visual comparisons passed, 96.01% line and 92.78% branch coverage. About 4 MiB less cumulative managed allocation per Markdown conversion; latency impact inconclusive. |
| Document layout configuration and validation progress | Complete ([PR #19](https://github.com/enijburg/OverlayPDF/pull/19)); 387 tests passed on Windows and WSL, with successful visual regression |
| CLI usability | Complete ([PR #20](https://github.com/enijburg/OverlayPDF/pull/20)); 411 tests passed on Windows and WSL, with successful visual regression |
| Document structure | Complete ([PR #21](https://github.com/enijburg/OverlayPDF/pull/21)); 446 tests passed on Windows and WSL, with successful visual regression |
| Native digital signature fields | Complete ([PR #22](https://github.com/enijburg/OverlayPDF/pull/22)); 494 tests passed on Windows and WSL, including signing round trip and visual regression |
| Ordered document composition | Complete ([PR #23](https://github.com/enijburg/OverlayPDF/pull/23)); 526 tests passed on Windows and WSL, with successful visual regression |
| PDF metadata and XMP | Complete ([PR #24](https://github.com/enijburg/OverlayPDF/pull/24)); 550 tests passed on Windows and WSL, with successful visual regression |
| Extended native Mermaid support | Complete ([PR #25](https://github.com/enijburg/OverlayPDF/pull/25)); 654 tests passed on Windows and WSL, with successful visual regression |
| Template authoring and validation | Complete ([PR #26](https://github.com/enijburg/OverlayPDF/pull/26)); 696 tests passed on Windows and WSL, with successful visual regression |
| Reusable rendering library distribution | Complete ([PR #27](https://github.com/enijburg/OverlayPDF/pull/27)); 706 tests passed on Windows and WSL, including library package and isolated consumer validation |
| Versioned application release packaging | Complete ([PR #28](https://github.com/enijburg/OverlayPDF/pull/28)); 709 tests passed on Windows and WSL, including native archive and installed tool checks |
| v1.0.0 release | Proposed final-version candidate; final revision validation, artifact/licensing review and explicit publication decision pending |
| Further PDF initialization and conversion optimization | Deferred until a concrete usage bottleneck is identified |
| Additional performance instrumentation and Native AOT | Deferred |

Retain the existing benchmark tooling for targeted regression investigations. Prioritize functionality, maintainability and usability; Native AOT is not a supported deployment mode.

### Engineering documentation

- [Architecture and dependency rules](docs/engineering/ARCHITECTURE.md)
- [Coding standards](docs/engineering/CODE_STANDARDS.md)
- [Rendering robustness](docs/engineering/RENDERING_ROBUSTNESS.md)
- [Visual regression workflow](docs/engineering/VISUAL_REGRESSION.md)
- [Performance profiling workflow](docs/engineering/PERFORMANCE.md)
- [Repository instructions](AGENTS.md)

---

## Acknowledgements

- [iText](https://itextpdf.com/) — PDF generation and manipulation
- [Markdig](https://github.com/xoofx/markdig) — Markdown parsing
- [Bouncy Castle](https://www.bouncycastle.org/csharp/) — Cryptography support

## License

This project is licensed under the [GNU Affero General Public License v3.0](LICENSE). iText is dual-licensed under AGPL/commercial terms; see [library licensing](docs/library/LICENSING.md) before integrating or distributing binaries.

## Author

**Ewart Nijburg** — [Troolean](https://troolean.com)
