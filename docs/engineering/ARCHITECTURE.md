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

## Validation

Roslyn/project-file guard tests enforce project ownership, dependency direction, central packages, renderer library ownership and the existing no-null-forgiving rule. Tests exercise the use-case handlers with in-memory recording ports, independent of iText. The existing PDF integration and CLI regression tests are retained. Coverage collection includes all production assemblies and preserves the 95% line / 90% branch thresholds and the narrowly scoped generated-regex source filter.

The architecture migration does not introduce cooperative cancellation, change the public CLI syntax or modify the PDF rendering algorithms. Binary compatibility for consumers compiled against the old renderer assembly is not provided. Validate Windows and Linux/WSL before merging.

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl
```
