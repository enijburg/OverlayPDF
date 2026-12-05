# Coding and validation standards

Adapted from the InvoiceBuddy development branch: .NET 11, C# 15, centrally managed NuGet dependencies, SDK analyzers, native MSTest/MTP and local validation.

## Mandatory gates

Run `pwsh ./scripts/Invoke-Validation.ps1`. The gate records the revision and SDK, restores with transitive vulnerability auditing, lists vulnerabilities, verifies formatting, builds, runs native MTP tests with a nonempty TRX report and mandatory coverage gates (at least 95% lines and 90% branches), and checks staged and unstaged diffs. Use `-IncludePublish` for deployment changes. Logs are retained under artifacts/validation.

Interactive validation uses the shared repository convention of numbered stages, a live spinner and elapsed time, with coloured terminal results. Use `-NoProgress` for plain, non-animated output; redirected output and unsupported console hosts use plain output automatically. The Windows wrapper accepts `-NoProgress` for standalone WSL validation, and nested WSL execution uses plain output in the parent step log. Commands continue to run in the original runspace and retain their existing logs and exit-code checks.

For intentional formatting cleanup use `pwsh ./scripts/Invoke-Validation.ps1 -SkipPull -ApplyFormat`, review the diff, then rerun the verification gate. Use `pwsh ./scripts/Invoke-CodeStyleAudit.ps1 -NoRestore` for read-only advisory findings.

## Rules

Apply the error-level IDE0005, IDE0090, IDE0300–IDE0306, IDE0130, IDE0161, CA1860, CA1848, CA1873 and MSTEST rules defined in .editorconfig. Retain the advisory semantic style rules, exact-type collection matching, LF source files, UTF-8 and ordered imports. Do not weaken rules to hide existing findings.

XML documentation generation is enabled for both projects so IDE0005 also runs during compilation. Production API documentation remains subject to CS1591. The test project explicitly exempts CS1591 only, since test methods describe behavior through their names and do not form a published API. All other compiler and analyzer diagnostics remain subject to the existing quality rules.

The project boundary and source syntax guards enforce the four production assemblies and test assembly, the reviewed dependency graph, test-only Roslyn usage, namespace ownership and absence of null-forgiving operators in production. Domain and Application reference no third-party packages; CLI code must not use iText or Markdig. See [architecture](ARCHITECTURE.md). The application remains portable; Windows/WPF, strong-name signing and InvoiceBuddy-specific financial constraints are deliberately omitted.

PDF dependencies remain at their existing compatible versions pending restore/audit and regression validation. Do not introduce unverified package upgrades. The migration is not complete until build, format, audit, tests and publish pass.

## Test organization

Follow the test vertical slices documented in [architecture](ARCHITECTURE.md). Keep a single native MSTest test assembly, with feature-owned tests under `Features/<Slice>/` and pure handler tests in `Application/` within their slice. Place shared infrastructure, domain, CLI and architecture tests in their explicit owning areas. Do not create root-level test classes, cross-slice test dependencies or broad shared fixtures that obscure ownership. Preserve every existing behavioral test and data row when moving tests. Ownership and namespace checks are mandatory.

## Structured logging

Use the source-generated `LoggerMessageAttribute` pattern already adopted in `PdfMerger` for all application `ILogger` calls. Declare the containing class partial and define private partial log methods with compile-time message templates, explicit levels and strongly typed arguments. Retain the injected logger; the .NET logging source generator uses the primary-constructor logger. For exceptions, use an `Exception` parameter rather than embedding exception text in a template. Do not use the allocating `LoggerExtensions.LogDebug/LogInformation/LogWarning/LogError` pattern, interpolated message templates or manual string formatting.

```csharp
public partial class Renderer(ILogger<Renderer> logger)
{
    public void RenderPage(int page)
    {
        LogPageRendered(page);
    }

    [LoggerMessage(LogLevel.Information, "Rendered page {Page}")]
    partial void LogPageRendered(int page);
}
```

The generated method checks whether the level is enabled before writing a message, avoids params-array allocations and avoids boxing supported value-type parameters. **CA1848 and CA1873 are errors**. The generated method cannot prevent expensive work in arguments evaluated before the method is entered; for expensive calls, formatting, enumeration or serialization used only for logging, use an explicit `logger.IsEnabled(level)` guard before evaluating those arguments. Do not add blanket suppressions or set `SkipEnabledCheck` merely to silence a diagnostic. Preserve message templates, severities and exception propagation during refactoring. CLI usage/errors written directly to the console and the low-level best-effort filesystem Trace fallback are separate from ILogger messages.

## JSON dependencies

Use the System.Text.Json implementation supplied by .NET 11. iText 9.4.0 already uses System.Text.Json in its .NET Standard assets, but requests Microsoft.Extensions.DependencyModel 1.1.0, which transitively requests Newtonsoft.Json 9.0.1. The application explicitly selects Microsoft.Extensions.DependencyModel 11.0.0 instead. No Newtonsoft.Json package pin or vulnerability suppression is needed. The architecture regression test checks the restored production dependency graph using System.Text.Json. Retire the override only after reviewing the dependency graph of an updated iText release.

## PDF reliability and resource access

Publish PDFs only via the same-directory staging mechanism. Never delete or truncate existing output before rendering and validation complete. Carry the immutable `PdfOutput` overwrite policy through the existing rendering ports. A no-overwrite request must reject an existing destination and enforce no replacement at the final move, including a destination created during rendering. Test this deterministically with a competing destination created by a controlled render callback. Preserve existing source document semantics by stamping rather than flattening pages. Reject signed/certified and encrypted source PDFs. Preserve source geometry; template scaling is explicit. The Markdown resource retriever rejects remote and out-of-root file access and enforces byte limits. Its single scoped CS0618 compatibility exception is required by pdfHTML 6.3.0, whose converter still uses the deprecated StyledXmlParser resource interface. Remove the exception when the library exposes the replacement IO resource interface. Never suppress security or analyzer diagnostics globally.

## Cancellation

All cancellation-aware production methods must forward their token to downstream operations (CA2016 is an error). Use an explicit trailing token on rendering ports and a default token only at caller-facing compatibility boundaries. Check cancellation before starting I/O or expensive work, between bounded resource reads, special blocks, pages and headings, and before publication. Do not introduce cancellation exceptions into generic rendering fallbacks. Use the existing atomic staging mechanism, retain original output and clean up temporary artifacts. The final pre-rename check is the last cancellation checkpoint; never report cancellation after a successful publication. Treat synchronous third-party calls as cooperative boundaries, not guaranteed interruptible operations. Cover token forwarding, pre-cancelled operations, interrupted rendering, wrapped cancellation, and successful publication followed by late cancellation with deterministic feature-owned tests.

## Rendering robustness

Keep template preflight read-only and share its configuration selection, binding, validation and path resolution with rendering. Reject unknown settings only in the opt-in authoring command, report failures per template, and check actual stationery geometry and stylesheet readability in Infrastructure. Keep the editor schema aligned with public DTO properties and enum values and distribute it with the configuration. Validate examples by rendering representative outputs. Preflight is not a PDF conformance, font coverage or visual correctness guarantee.

Apply metadata only to the final staged PDF, not source documents or composition intermediates. Validate configured strings and custom-property names; never permit custom keys to overwrite reserved Info keys. When updating existing XMP, replace explicitly configured author and keyword arrays to prevent stale metadata, and retain unrelated namespaces. Keep the default metadata path unchanged, retain cancellation and atomic publication, and inspect both serialized Info and XMP in tests. Do not describe descriptive metadata replacement as complete sanitization.

For composition, copy pages and AcroForm widgets through the rendering library rather than rasterizing. Normalize source-local destinations and namespace field roots on private working copies. Check copied field identities, values and widget pages, local link mappings, global TOC page offsets and marker replacement; do not silently merge identically named fields or retain unresolved links. Apply stationery and numbering only to the assembled output. Reject unsupported form/signature/navigation structures, preserve source files and retain the existing output on any failure.

Keep extended Mermaid parsing bounded by input and diagram cardinality limits. Render only explicitly supported syntax; preserve the complete escaped source and issue a structured warning for unsupported constructs instead of producing a partial diagram. Never interpolate untrusted labels into SVG attributes or executable markup. Use invariant numeric geometry, validated palette values, escaped text, bounded scaling and cooperative cancellation. Preserve the legacy flowchart and timeline paths and test SVG semantics, coordinates and actual embedded PDF output.

Keep literal code and raw HTML blocks out of Markdown directive replacement; derive custom block recognition from the parser's source spans and complete fences. Resolve document-structure directives from the parsed Markdown tree and the existing heading IDs, not global text replacement. When TOC page numbers are enabled, verify the final destination mapping against the displayed numbers and bound re-rendering; never publish an unresolved or non-converging table of contents. Preserve the final PDF's existing forms, links, bookmarks, cancellation and staging semantics. Preserve existing generated signature field names when unique and allocate deterministic suffixes for collisions. Native digital signature fields must be explicitly requested by syntax and tracked through a per-document manifest; never infer field type from arbitrary PDF field names. Validate placeholder type, uniqueness and geometry before replacing it with an unsigned native widget, and fail closed on missing or ambiguous placeholders. Test the actual serialized AcroForm structures and signability with ephemeral test-only key material; production must not handle certificates or private keys. Malformed timeline rows must not corrupt valid rows; finite duration and chart geometry checks keep task bars within the timeline area.

Source reading and local resource retrieval are Infrastructure responsibilities. Enforce the documented 32 MiB Markdown source limit, strict UTF decoding with BOM support, 16 MiB per-resource and 64 MiB cumulative resource limits, and 40-million-pixel local PNG header limit. Preserve the first resource failure even when pdfHTML catches its exception. These are bounded input checks, not guarantees about total decoded memory, arbitrary image types, data URLs, or malicious/concurrently modified files. Retain the existing staging/publication and cancellation contracts; test that failed rendering cannot overwrite an existing destination.

## Visual regression

Rendering changes require the opt-in visual gate described in [VISUAL_REGRESSION.md](VISUAL_REGRESSION.md). Keep a full Git SHA as the immutable reference. Render reference and candidate independently using the same fixture inputs, options, host and rasterizer. Compare dimensions, ordered page counts and exact RGB values at 144 DPI; never silently skip a missing dependency or automatically refresh the reference. Review reference and candidate images and any differences before approving intentional changes. Python and Poppler are test-only prerequisites; preserve the mandatory .NET test/coverage gate and all production dependency boundaries.

## Performance measurement

Use [PERFORMANCE.md](PERFORMANCE.md). Keep the `OverlayPDF.Performance` diagnostic source at the CLI/Infrastructure boundary, with fixed phase names and no document content, paths or sensitive tags. No collector is installed in normal CLI execution. Scope durations and allocation deltas are inclusive; do not sum overlapping phases. The profiling option must preserve exit codes, cancellation and atomic publication. Run uninstrumented timings separately from profile samples using fresh processes and deterministic inputs, retain the raw data and require comparable build/host/settings metadata for baseline comparisons. Benchmark self-tests exercise methodology; they are not a substitute for application tests or visual regression. Do not introduce thresholds before establishing a reproducible baseline. Keep document-bound PDF resources (including page-number fonts) scoped to their owning output document. Reuse them within the document when safe, but do not place them in static caches or reuse them across documents. Validate the actual serialized resource references, text, rotation, and exact rendered appearance. Distinguish the page-decoration loop from PDF reopen, outline generation and closing costs in diagnostic reports. Measure PDF preparation with ordered child spans that separately cover HTML setup, document construction, converter configuration and font initialization; retain the inclusive parent phase for comparison. Add diagnostic boundaries without altering resource lifetimes or registration order. Do not infer the cause of first-use library allocations from the name of a broad phase alone. For standard-font registration, preserve all 14 names, order, descriptors, default encoding selection and custom-font precedence. The library's parsed FontProgram cache is distinct from document-bound PdfFonts; do not introduce a separate static font/provider cache. Measure fresh-process allocations and timings, and validate emitted text/fonts/geometry and pinned visuals before accepting a font initialization change.

## Cross-platform validation

On Windows, `pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl` adds Linux validation using Ubuntu-24.04 by default. `Invoke-WslTests.ps1` also supports standalone validation and an explicit Linux mount path. The Windows working tree must be clean; the wrapper exports the committed revision into a temporary native Linux checkout without sharing build intermediates. Both operating systems enforce the same coverage floors and publish gates. Linux reports are copied to `artifacts/wsl-validation`. Native Linux checkouts can run the standard validation script directly. WSL remains an opt-in host capability; no Windows-only dependencies or automatic CI are introduced.

## Coverage scope

All four production assemblies are measured using native MTP coverage, with an explicit module allowlist and mandatory presence checks for every production assembly. Coverage floors apply to the combined line and branch counts. Splitting projects must not silently drop code from coverage. Only the SDK-generated `obj/**/RegexGenerator.g.cs` source is excluded from coverage via the collector's source filter. Do not exclude authored methods, compiler-generated closures, async state machines or entire renderer types. Regex behavior must still be exercised through the application's public behavior. The pre-filter report measured 80.49% lines and 71.89% branches; the equivalent authored-source baseline was 89.21% lines (1174/1316) and 80.31% branches (734/914). The pre-architecture Windows Release validation on 2026-12-04 passed 173 tests with 95.67% line and 90.59% branch coverage; publication and explicit 95%/90% thresholds also passed. All default validation runs now collect coverage and enforce minimum floors of 95% lines and 90% branches, including the optional pre-commit hook. Explicit threshold parameters may raise but never lower these floors. Missing coverage reports or branch metrics fail validation. `-IncludeCoverage` is retained for compatibility but is no longer required.
