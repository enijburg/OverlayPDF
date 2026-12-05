# OverlayPDF architecture

## Scope

OverlayPDF is a one-shot document processing application. Its three use cases are generating PDFs from Markdown (with optional stationery), applying stationery to existing PDFs and composing ordered Markdown/PDF documents. The domain models document locations, supported formats, stationery pairs and PDF page layout. It does not invent aggregates, repositories, persistence or an event bus for a stateless rendering workflow.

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

Arrows indicate compile-time dependencies. Domain and Application have no external package references. Application knows rendering ports, not implementations. The CLI composes the services and translates configuration/argument/processing errors into the existing exit codes. Infrastructure implements the rendering ports and owns iText, Markdig, logging adapters, filesystem staging, PDF-specific options and template composition. No other production assembly uses iText or Markdig directly. The renderer and options types retain their original C# namespaces through the Infrastructure project's explicit root namespace; their assembly identity changes. The executable remains named OverlayPDF. Infrastructure also exposes a file-based `OverlayPdfClient` facade over the existing typed use-case handlers. Its direct factory accepts rendering options and an optional caller-owned logger factory, snapshots mutable nested settings and does not start a host. `AddOverlayPdf` registers a single read-only configuration snapshot, transient clients/handlers/adapters and existing host logging (or null logging). The CLI shares this registration, keeping exit-code translation and configuration resolution in the executable. No iText or Markdig types are exposed through the facade. The supported integration facade targets .NET 11; the proposed first stable API is v1.0.0, pending release approval. Do not claim compatibility with preview package builds.

## Vertical slices

| Slice | Command | Handler | Port | Adapter |
| --- | --- | --- | --- | --- |
| Generate Markdown PDF | GenerateMarkdownPdfCommand | GenerateMarkdownPdfHandler | IMarkdownPdfRenderer | PdfGenerator |
| Stamp existing PDF | StampExistingPdfCommand | StampExistingPdfHandler | IExistingPdfRenderer | PdfMerger |
| Compose documents | ComposeDocumentsCommand | ComposeDocumentsHandler | ICompositionPdfRenderer | PdfDocumentComposer |

The Markdown handler chooses standalone rendering or a complete stationery pair. The existing-PDF handler requires a PDF source and a complete stationery pair. Commands are immutable and handlers reject a source of the wrong kind before calling an adapter. No mediator library is required.

## Domain values

- DocumentPath: nonempty normalized absolute path; no filesystem access.
- DocumentInput: normalized path plus supported Markdown or PDF input kind.
- PdfOutput: normalized PDF destination and immutable overwrite policy (replace on successful publication or require a new destination).
- TemplateName: rejects unsafe filename suffixes.
- StationeryTemplates: a complete first-page and continuation-page pair; a partial pair cannot be constructed.
- PageMargins: six immutable nonnegative, finite margins with content-area validation.
- PageGeometry: finite crop origin, positive dimensions, orthogonal rotation, visible width and one-point geometry matching.

The three existing library assemblies are separately packed as OverlayPDF.Domain, OverlayPDF.Application and OverlayPDF.Library (the latter contains OverlayPDF.Infrastructure.dll). They retain normal NuGet project dependencies and a common version instead of bundling dependency binaries into one package. The CLI is not a library package; its optional `PackOverlayPdfTool` mode creates a separate portable framework-dependent OverlayPDF.Tool package with the published runtime assemblies. A package-only consumer validates the library distribution boundary; AGPL metadata, license and corresponding source accompany local packaging. All projects import the shared `Version.props`, with an explicit Version override supported by the packaging scripts. The CLI reports its assembly informational version without the source-revision suffix. Native x64 release archives are generated and executed on their corresponding host, and the .NET tool is installed and exercised in a temporary tool path. No new production project, runtime dependency, public push or signing step is introduced.

Configuration binding continues to use the existing PdfOverlayOptions DTO and existing JSON keys. Before rendering, options validate into immutable PageMargins. The iText page geometry adapter maps PDF page metadata to the domain geometry value. File existence, actual PDF validation, resource retrieval, atomic publication and source/output collision checks remain at the appropriate I/O boundary. Paths represent lexical locations, not verified filesystem identities.

The CLI owns explicit configuration-file selection, argument parsing, template discovery, template preflight and input/output path resolution. `CliTemplateSettings` shares template selection, binding and path resolution between rendering and preflight; the latter opts into strict public DTO shape checks and unknown-key rejection. Infrastructure `PdfTemplateValidator` owns read-only asset checks and PDF geometry inspection, using the existing options and stationery rules. The authoring command is a configuration check, not a rendering use case, and needs neither an input document nor a `PdfOutput`. The shipped JSON schema is an editor aid, with tests that detect missing public properties and enum values; runtime options validation remains authoritative. The template catalog lists configured names without opening stationery or input files and shares default-name selection with rendering. An explicit JSON configuration replaces the default configuration sources; relative configuration-owned paths are resolved before constructing the request. All application slices carry the same `PdfOutput` value to their rendering ports. Infrastructure enforces the overwrite policy when publishing the final staged PDF, not on internal temporary files. Legacy direct renderer calls retain replace-on-success behavior.

## Cooperative cancellation

The console entry point owns a disposable cancellation scope and translates console cancellation events into one CancellationToken. The CLI passes that token to the service, which forwards it to the application command handlers and their rendering ports. Domain values remain independent of cancellation and I/O.

- The handlers check cancellation before calling their rendering ports. They do not check it after the adapter returns successfully: a successful adapter return means that publication has already completed.
- The infrastructure checks cancellation before rendering, between Markdown special blocks, during heading processing, while reading bounded local resource chunks, and between PDF pages and outline entries. Library calls that do not accept a cancellation token remain synchronous. After pdfHTML conversion, the resource retriever checks cancellation even if pdfHTML swallowed an exception from a resource callback.
- AtomicPdfOutput checks cancellation before staging, before rendering, after rendering and before the final same-directory rename. A cancellation requested during rendering also takes precedence over a wrapped synchronous-library error, preserving that error as the inner exception. Cancellation raised before publication never overwrites an existing destination. Staging and intermediate PDF cleanup remains best-effort on filesystem failure.
- The final pre-rename check defines the cooperative commit boundary. A cancellation racing with publication can lose the race to the rename; a successful rename is a successful operation. Do not throw cancellation after publication.
- CLI exit code 130 is used when cancellation interrupts the operation. The console event handler is unregistered and its token source is disposed on exit. Repeated cancellation requests are safe.

CancellationToken is an optional trailing parameter on public rendering and handler methods and an explicit parameter on rendering ports. Existing ordinary source call sites can omit it, but consumers compiled against the old signatures and custom port implementations must be rebuilt or updated. CA2016 is an error in production source. No additional dependencies, forced thread interruption or background rendering tasks are introduced.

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
    Diagnostics/            # Opt-in performance profile contract
  Shared/
    Application/            # Reusable recording rendering ports
    Logging/                # Structured log capture
    Pdf/                    # Shared PDF fixtures, options and atomic publication tests
  Architecture/             # Repository dependency and source ownership rules
  Properties/               # Test assembly settings
```

Features own their handler tests, infrastructure adapter regressions and feature-specific helpers. Shared is reserved for behavior or fixtures genuinely used by multiple features. Domain and application handler tests do not depend on iText, Markdig or the shared PDF test fixtures. CLI tests may compose the complete runtime. Do not reference sibling test feature namespaces. The repository guard discovers application handler slices and checks their corresponding test ownership and imports. The existing namespace guard continues to enforce physical folder alignment.

The test project retains its assembly identity, package references, test runner and coverage settings. Moving tests changes fully qualified test names; update external test filters accordingly. The existing behavioral test methods and data rows are retained.

## Rendering robustness boundary

MarkdownSourceReader validates bounded source bytes and strict text encoding. MarkdownProcessor recognizes real, closed custom fences using Markdig source locations and applies edits against the original text, keeping literal code and raw HTML outside directive replacement. Its per-document signature field-name registry prevents duplicate generated form names. TimelineRenderer validates task durations and scales bars into the fixed viewport. LocalMarkdownResourceRetriever preserves its existing access and byte-limit policy, records I/O failures, and checks local PNG header dimensions before decoding. These responsibilities remain in Infrastructure; no new dependencies or application/domain responsibilities are introduced.

Metadata is a final-document rendering concern configured through `PdfOverlayOptions.Metadata`. The CLI parses and merges optional overrides before configuration validation. `PdfMetadataWriter` applies the explicit policy inside existing Infrastructure finalization/stamping/composition paths, synchronizing supported Info properties with XMP and avoiding additional processing when no changes are requested. Composed documents suppress metadata overrides in intermediate Markdown and TOC renders and apply them once to the assembled output. Unspecified descriptive properties are preserved in Merge mode; Replace removes only the four supported descriptive fields when omitted. Custom properties merge, and unrelated XMP namespaces are retained. The existing producer, date and PDF conformance behavior remains the library's responsibility. Metadata editing is not sanitization or a conformance claim.

Composition is a separate application slice with an immutable ordered input snapshot, destination and optional stationery pair. The Infrastructure composer renders each Markdown input against its original resource root and the final stationery geometry, suppressing per-part footers and TOCs. Private normalized PDF copies isolate form-field names and local destinations before page copying with iText's form-aware copier. It verifies copied field types, values, widget counts and page references, and local link page mappings. Namespaced named destinations and remapped outline trees retain source navigation. An optional front-matter TOC is rendered against actual content offsets and checked for stable pagination; temporary URI markers are converted to local PDF destinations before publication. Stationery and page numbers are applied once to the complete document. Unsupported signing/form/navigation semantics fail closed. Page-oriented composition is not a general catalog merger; document-level metadata, attachments, JavaScript and conformance/tag structures are outside its preservation contract. See the README composition documentation.

Extended Mermaid rendering stays in Infrastructure. The existing flowchart renderer is unchanged; bounded line-oriented parsers for sequence, state, class, ER and Gantt subsets use a shared escaped SVG drawing surface with invariant geometry. Relationship diagrams use deterministic axis layouts and separate routing lanes; they are not a full Mermaid layout engine. Optional per-template dimensions and palette settings are forwarded by Markdown preprocessing. Unsupported or over-limit extended syntax returns escaped source with a structured warning, while cancellation propagates unchanged. No browser, JavaScript runtime, remote service or new package dependency is required.

Native digital signature fields are opt-in through the complete top-level `digital-signatures` fence. The shared signature table renderer allocates field names across both kinds of block and returns an explicit native-field manifest from preprocessing. pdfHTML creates temporary text widgets to establish the exact page geometry; `DigitalSignatureFieldFinalizer` replaces only recorded blank, flat, single-widget placeholders using the native iText signature field builder. It applies the configured unsigned widget appearance and sets the AcroForm signature-exists flag. Finalization occurs in the existing standalone or stationery stamping pass after TOC pagination, and publication still occurs only after success. No certificate, private key or signing service belongs to the production workflow.

Document structure is an optional Markdown rendering concern. `MarkdownDocumentStructure` uses the existing Markdig tree and extracted heading IDs, after heading numbering, to resolve explicit cross-references and insert generated TOC HTML at a selected top-level block boundary. `MarkdownTableOfContents` encodes headings and titles as text, resolves logical page numbers from the actual PDF destination tree, and bounds reflow to three numbered passes after the provisional conversion. The parsed Markdown, generated signature names, stylesheet and template geometry remain consistent between passes. Only the final content PDF is stamped or finalized; failures and cancellation do not publish provisional PDFs. Non-numbered TOCs and ordinary documents use one conversion. No renderer port or domain dependency changes are required.

The source and PNG limits are conservative fixed defaults (32 MiB and 40 million pixels respectively); they do not bound all renderer allocations or replace the third-party decoder's validation. Existing PDF publication remains atomic. See the [rendering robustness workflow](RENDERING_ROBUSTNESS.md).

## Visual regression boundary

Visual comparisons are black-box CLI tests outside the production assemblies and the existing MSTest coverage suite. The standalone Python/Poppler harness under `scripts/visual-regression/` renders fixed synthetic fixtures against a pinned reference revision and the candidate on the same host. It retains per-page images and a machine-readable report. The optional validation step can also run inside the isolated WSL checkout, with reports copied back by the existing wrapper. The harness adds no production references, test project, or coverage exclusions. See [visual regression workflow](VISUAL_REGRESSION.md).

## Performance diagnostic boundary

`PerformanceDiagnostics` exposes the BCL `ActivitySource` named `OverlayPDF.Performance`. Fixed-name scopes in the CLI and Infrastructure describe argument/configuration processing, Markdown and PDF rendering, stationery, output validation and publication. Domain and Application remain independent of diagnostics. No new package, project or renderer-port dependency is introduced. Normal CLI execution installs no collector; the explicit environment flag `OVERLAYPDF_PROFILE=1` enables a process-local listener and one JSON report on stderr. The listener isolates the invocation by trace ID and records monotonic elapsed time, managed allocation deltas and GC counts. Optional output page-count tags contain only numeric metadata. No document paths or source text are included in the profile.

The benchmark harness remains external to production. It uses Python standard-library tooling and the existing synthetic PDF fixture writer, separates uninstrumented and instrumented subprocess samples, validates output and profile records, and retains provenance and raw measurements. See [performance profiling workflow](PERFORMANCE.md).

## Validation

Roslyn/project-file guard tests enforce project ownership, dependency direction, central packages, renderer library ownership and the existing no-null-forgiving rule. Tests exercise the use-case handlers with in-memory recording ports, independent of iText. The existing PDF integration and CLI regression tests are retained. Coverage collection includes all production assemblies and preserves the 95% line / 90% branch thresholds and the narrowly scoped generated-regex source filter.

The architecture migration retains the public CLI syntax and PDF rendering algorithms. Binary compatibility for consumers compiled against the old renderer assembly is not provided. Validate Windows and Linux/WSL before merging.

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl
```
