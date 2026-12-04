# Repository instructions

Follow [engineering standards](docs/engineering/CODE_STANDARDS.md). Preserve existing CLI, template, PDF, Markdown, Mermaid, signature, link and bookmark behavior. Keep the executable composition root separate from rendering responsibilities; keep PDF and Markdown dependencies at their owning boundaries. Do not introduce unrelated architectural refactoring in a quality-only change.

Follow [architecture and dependency rules](docs/engineering/ARCHITECTURE.md). Domain and Application have no external package references; renderers and iText/Markdig belong exclusively to Infrastructure. Application use cases are vertical slices, each with a command, handler and rendering port. Keep the existing renderer namespaces for source compatibility; Infrastructure intentionally declares `RootNamespace=OverlayPDF`. Use validated immutable domain values at use-case boundaries rather than interchangeable strings or independent nullable template paths.

- Use .NET 11, C# 15, SDK analyzer level 11.0, nullable analysis, deterministic builds, warnings as errors, central package versions and mandatory build-time style enforcement.
- Use file-scoped namespaces matching physical ownership, exact-type collection expressions (IDE0300–IDE0306), target-typed creation (IDE0090) and collection properties (CA1860). Prefer primary constructors and pattern matching where appropriate. No null-forgiving operators to bypass invariants, blanket suppressions or reflection-based private-state access.
- Use source-generated `[LoggerMessage]` partial methods for all application `ILogger` messages, matching the pattern in `PdfMerger`. CA1848 and CA1873 are build errors. Use structured placeholders, pass exceptions separately, and guard expensive argument computation with `IsEnabled` at the call site; generated methods do not defer evaluation of their arguments. Do not introduce `LogInformation`, `LogDebug`, `LogWarning`, or other `LoggerExtensions` calls or suppress these rules.
- Use the framework-provided System.Text.Json for JSON. Do not introduce Newtonsoft.Json into the production dependency graph. Preserve the DependencyModel version override until iText no longer requires its legacy minimum version.
- Use MSTest.Sdk 4.5.3 with native MTP and specific assertions (MSTEST0037). No legacy test SDK, xUnit, CollectionAssert or StringAssert. Keep tests isolated and use unique temporary files.
- Run the mandatory validation script before marking changes ready. Every run must measure coverage across all four production assemblies and enforce at least 95% line and 90% branch coverage. Do not lower the floors or broaden coverage exclusions. Review advisory diagnostics using the code-style audit. Never claim unexecuted checks passed.
- Preserve PDF semantics and layout; test output content, annotations and fields rather than file existence alone. Keep private documents and fonts out of Git.
- Validate cross-platform changes using `Invoke-Validation.ps1 -IncludePublish -IncludeWsl` on Windows or native Linux validation. WSL must use the exact committed revision in an isolated Linux checkout and enforce the same coverage floors.
- No automatic CI or signing prerequisites are introduced by this migration.

Install optional local hook: `git config --local core.hooksPath .githooks`.
