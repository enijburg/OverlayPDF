# OverlayPDF architecture

## Scope

OverlayPDF is a one-shot document processing application. Its two use cases are generating PDFs from Markdown (with optional stationery) and applying stationery to existing PDFs. The domain models document locations, supported formats, stationery pairs and PDF page layout. It does not invent aggregates, repositories, persistence or an event bus for a stateless rendering workflow.

## Assembly graph

```mermaid
flowchart TD
    CLI["OverlayPDF (CLI)"] --> Application["OverlayPDF.Application"]
    CLI --> Infrastructure["OverlayPDF.Infrastructure"]
    CLI --> Domain["OverlayPDF.Domain"]
    Infrastructure --> Application
    Infrastructure --> Domain
    Application --> Domain
    Tests["OverlayPDF.Tests"] --> CLI
    Tests --> Infrastructure
    Tests --> Application
    Tests --> Domain
```

Arrows indicate compile-time dependencies. Domain and Application have no external package references. Application knows rendering ports, not implementations. The CLI composes the services and translates configuration/argument/processing errors into the existing exit codes. Infrastructure implements both rendering ports and owns iText, Markdig, logging adapters, filesystem staging, PDF-specific options and template composition. No other production assembly uses iText or Markdig directly. The renderer and options types retain their original C# namespaces through the Infrastructure project's explicit root namespace; their assembly identity changes. The executable remains named OverlayPDF.

## Vertical slices

| Slice | Command | Handler | Port | Adapter |
| --- | --- | --- | --- | --- |
| Generate Markdown PDF | GenerateMarkdownPdfCommand | GenerateMarkdownPdfHandler | IMarkdownPdfRenderer | PdfGenerator |
| Stamp existing PDF | StampExistingPdfCommand | StampExistingPdfHandler | IExistingPdfRenderer | PdfMerger |

The Markdown handler chooses standalone rendering or a complete stationery pair. The existing-PDF handler requires a PDF source and a complete stationery pair. Commands are immutable and handlers reject a source of the wrong kind before calling an adapter. No mediator library is required.

## Domain values

- DocumentPath: nonempty normalized absolute path; no filesystem access.
- DocumentInput: normalized path plus supported Markdown or PDF input kind.
- PdfOutput: normalized PDF destination.
- TemplateName: rejects unsafe filename suffixes.
- StationeryTemplates: a complete first-page and continuation-page pair; a partial pair cannot be constructed.
- PageMargins: six immutable nonnegative, finite margins with content-area validation.
- PageGeometry: finite crop origin, positive dimensions, orthogonal rotation, visible width and one-point geometry matching.

Configuration binding continues to use the existing PdfOverlayOptions DTO and existing JSON keys. Before rendering, options validate into immutable PageMargins. The iText page geometry adapter maps PDF page metadata to the domain geometry value. File existence, actual PDF validation, resource retrieval, atomic publication and source/output collision checks remain at the appropriate I/O boundary. Paths represent lexical locations, not verified filesystem identities.

## Test vertical slices

Keep one native MSTest test project, organized by application feature rather than a flat list of renderer classes.

```text
tests/OverlayPDF.Tests/
  Features/
    GenerateMarkdownPdf/
      Application/          # Pure handler/port tests
      Diagrams/             # Mermaid, flowcharts and timelines
      Markdown/             # Markdown preprocessing
      Navigation/           # Bookmarks, links and named destinations
      PageNumbers/          # Footer text and coordinates
      Resources/            # Local-resource access policy
      Signatures/           # Signature blocks and AcroForm behavior
      MarkdownLoggingTests.cs
      MarkdownStationeryValidationTests.cs
    StampExistingPdf/
      Application/          # Pure handler/port tests
      PdfMergerTests.cs
      PdfMergerLoggingTests.cs
      PdfStampingValidationTests.cs
  Domain/                   # Domain value invariants
  Cli/                      # Argument parsing, configuration and orchestration
    Logging/                # CLI diagnostics and console formatting
  Shared/
    Application/            # Reusable recording rendering ports
    Logging/                # Structured log capture
    Pdf/                    # Shared PDF fixtures, options and atomic publication tests
  Architecture/             # Repository dependency and source ownership rules
  Properties/               # Test assembly settings
```

Features own their handler tests, infrastructure adapter regressions and feature-specific helpers. Shared is reserved for behavior or fixtures genuinely used by multiple features. Domain and application handler tests do not depend on iText, Markdig or the shared PDF test fixtures. CLI tests may compose the complete runtime. Do not reference sibling test feature namespaces. The repository guard discovers application handler slices and checks their corresponding test ownership and imports. The existing namespace guard continues to enforce physical folder alignment.

The test project retains its assembly identity, package references, test runner and coverage settings. Moving tests changes fully qualified test names; update external test filters accordingly. The existing behavioral test methods and data rows are retained.

## Validation

Roslyn/project-file guard tests enforce project ownership, dependency direction, central packages, renderer library ownership and the existing no-null-forgiving rule. Tests exercise the use-case handlers with in-memory recording ports, independent of iText. The existing PDF integration and CLI regression tests are retained. Coverage collection includes all production assemblies and preserves the 95% line / 90% branch thresholds and the narrowly scoped generated-regex source filter.

The architecture migration does not introduce cooperative cancellation, change the public CLI syntax or modify the PDF rendering algorithms. Binary compatibility for consumers compiled against the old renderer assembly is not provided. Validate Windows and Linux/WSL before merging.

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl
```
