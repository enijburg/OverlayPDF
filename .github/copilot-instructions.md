# Copilot instructions

Follow [AGENTS.md](../AGENTS.md) and [engineering standards](../docs/engineering/CODE_STANDARDS.md). Preserve PDF rendering and CLI behavior; use .NET 11, C# 15, native MSTest/MTP, centralized dependencies, strict analyzer gates and mandatory minimum coverage of 95% lines and 90% branches. Use source-generated `[LoggerMessage]` partial methods for all `ILogger` messages, following the PdfMerger pattern; guard expensive arguments with `IsEnabled` before computing them. CA1848 and CA1873 are errors. Never claim unexecuted checks passed.

Follow the [test vertical slices](../docs/engineering/ARCHITECTURE.md#test-vertical-slices). Keep tests and feature-specific fixtures with their owning use case, use Shared only for genuinely reusable behavior, and preserve the single MSTest test project and mandatory ownership checks.

Forward cancellation tokens across all use-case boundaries (CA2016 is a production error). Preserve the atomic publication contract: cancellation before the final rename discards staging, while successful publication must never be reported as cancelled.

Rendering changes require the [visual regression workflow](../docs/engineering/VISUAL_REGRESSION.md). Preserve the pinned reference and exact pixel comparison; never automatically approve changed visual output.
