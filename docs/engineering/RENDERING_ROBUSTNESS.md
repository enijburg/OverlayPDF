# Rendering robustness

## Contracts

This work addresses concrete failures in the existing Markdown renderer without changing its normal document styles, template geometry or PDF publishing workflow.

| Concern | Contract |
| --- | --- |
| Source bytes | Read in 64 KiB chunks, at most 32 MiB. Strict UTF-8, and BOM-detected UTF-8/16/32, without silent replacement characters. |
| Directives | Interpret complete top-level signature, timeline and Mermaid fences only. Preserve literal fenced/indented code, inline code, nested/unclosed fences and raw HTML. Apply page breaks and date placeholders outside protected source spans. |
| Form fields | Keep existing unique names; reserve independent deterministic names for duplicate generated fields within a table and across all signature blocks. |
| Timeline | Skip malformed/overflowing tasks without losing valid tasks; scale task bars and tick positions within the available horizontal range. |
| Local resources | Preserve 16 MiB individual/64 MiB cumulative limits and existing path policy; remember first access failure. Reject malformed or oversized local PNG headers before handing bytes to the decoder. |
| Failure and cancellation | Do not publish partial output; retain previous destination and clean staging files through AtomicPdfOutput. |

### Compatibility decisions

The 32 MiB source and 40,000,000 PNG-pixel limits are new fixed bounds, chosen to prevent accidental extreme input sizes while permitting ordinary large documents. They are not a complete decoded-memory limit. Inline data URLs and non-PNG formats are not subject to the PNG-header check. The underlying PDF and image decoders still own full format validation; this is not a hostile-file sandbox.

Only BOM-based UTF-16/32 is recognized, as with the previous text reader. Malformed text formerly replaced by the decoder now fails. Missing local assets formerly liable to be silently omitted now fail rendering. Unsupported or incomplete custom fence examples remain literal. Invalid timeline duration text is not silently interpreted as a different duration. Date replacement in literal code/HTML is intentionally disabled. Duplicate generated form names now identify independent fields; the first available name keeps the original naming convention. These are deliberate correctness changes.

Source location parsing adds a preprocessing pass only when directives or literal fences may be present. No performance guarantee is inferred; profiling is a subsequent task.

## Validate

```powershell
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish
pwsh ./scripts/Invoke-WslTests.ps1 -IncludeVisualRegression
```

With Python and Poppler installed on both hosts, use the combined `-IncludePublish -IncludeWsl -IncludeVisualRegression` invocation instead.

Feature-owned MSTest regressions cover literal code and fence boundaries, strict Unicode decoding and file size, missing/directory and aggregate-limited resources, PNG header bounds, independent form values, long or malformed timelines, a multi-section document, and failure preserving the existing destination. No coverage exclusions, package changes or thresholds are introduced. The original visual reference revision remains pinned; inspect any differences before accepting intentional output changes. No reference is automatically regenerated from the candidate.

Broader raster format validation, total decoded-memory budgets, embedded font coverage across scripts, concurrent filesystem manipulation, and complex existing-PDF corpus testing remain separate follow-up work.
