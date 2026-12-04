# Copilot instructions

Follow [AGENTS.md](../AGENTS.md) and [engineering standards](../docs/engineering/CODE_STANDARDS.md). Preserve PDF rendering and CLI behavior; use .NET 11, C# 15, native MSTest/MTP, centralized dependencies, strict analyzer gates and mandatory minimum coverage of 95% lines and 90% branches. Use source-generated `[LoggerMessage]` partial methods for all `ILogger` messages, following the PdfMerger pattern; guard expensive arguments with `IsEnabled` before computing them. CA1848 and CA1873 are errors. Never claim unexecuted checks passed.
