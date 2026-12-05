# Performance profiling and benchmarking

## Purpose

Measure before optimizing. The benchmark reports fresh-process CLI latency, rendering throughput and opt-in managed allocation/phase measurements on Windows or Linux. It does not impose a machine-specific timing budget, replace correctness tests or automatically tune the renderer.

## Run

Prerequisites: Python 3.10+, PowerShell 7 for the wrapper, Git and the .NET SDK selected by global.json. No Poppler is needed for benchmarks; it remains a visual-regression prerequisite. The wrapper runs deterministic Python harness tests first. Use a clean committed checkout and a new report directory under ignored artifacts or outside the repository.

```powershell
# Smoke test: all five workload kinds
pwsh ./scripts/Measure-Performance.ps1 -SectionCounts 1 -Iterations 1 -ProfileIterations 1

# Baseline
pwsh ./scripts/Measure-Performance.ps1 -SectionCounts 1,10,100 -Iterations 20 -ProfileIterations 3

# Same host/settings, later revision
pwsh ./scripts/Measure-Performance.ps1 -SectionCounts 1,10,100 -Iterations 20 -ProfileIterations 3 -Baseline 'artifacts/performance/<run>/summary.json'

# Selected workload, profile only
pwsh ./scripts/Measure-Performance.ps1 -Profiles Markdown,Stationery -SectionCounts 100 -Mode Profile
```

Use the same commands in a native Linux/WSL checkout (prefer its native filesystem over a mounted Windows drive). To run without PowerShell:

```bash
python3 -m unittest discover -s scripts/performance -p 'test_*.py' -v
python3 scripts/performance/measure.py --sections 1 10 100 --iterations 20 --profile-iterations 3
```

On Windows use python instead of python3, or specify the Python executable with `-PythonExecutable`. Parameters `-SectionCounts` (1–1000), `-Iterations` (1–100) and `-SkipBuild` retain their existing purpose. `-Profiles` selects Startup, Markdown, Stationery, Stamp and Rich; `-Mode` selects Timing, Profile or Both (default). Default timing iterations: 5; profiling iterations: 2; cache warmups: 1; per-process timeout: 300 seconds. A small smoke run is not a statistical baseline. Prefer at least 20–30 timing samples for a useful tail estimate. `-OutputDirectory` chooses a new directory. `-SkipBuild` copies existing Release output, whose source revision cannot be guaranteed; baseline comparison rejects reused builds.

## Fixtures

| Profile | Work |
|---|---|
| Startup | CLI help, without host configuration or rendering |
| Markdown | Standalone headings, text, tables, page breaks, bookmarks and page numbers |
| Stationery | Same Markdown with distinct first and continuation templates |
| Stamp | Independently generated existing PDF, with the requested number of pages, stamped with stationery |
| Rich | Standalone Markdown plus fixed Mermaid, timeline, signature blocks and a local SVG |

Fixtures use Helvetica, explicit margins, fixed dates and the existing deterministic geometric PDF writer. The requested Markdown section count is not assumed to be the actual PDF page count. In profile mode the outermost output validation phase records the final count. Stamp verifies the exact requested page count; Markdown verifies at least the requested number of sections. Rich includes additional fixed content. The pages-per-second estimate in Both mode uses the observed pages from the separate instrumented samples and the uninstrumented median time; Timing-only mode does not report observed page counts or pages per second.

## Timing methodology

Publish a fresh Release application into the report directory. Replace its copied configuration with fixed synthetic fixture settings for each workload. The working tree and the user's actual appsettings.json are unchanged. Remove inherited application configuration overrides from child processes; preserve runtime GC/JIT tuning and record known relevant settings. All warmup and timing processes have profiling disabled. Warmups may populate OS caches, but every measured sample starts a new CLI process. These are fresh-process latencies, not a cold OS-cache guarantee.

Measure subprocess startup, execution, output capture and exit using Python's monotonic perf counter. Input preparation, build, warmups, log writes and output checks are outside the measured interval. Delete any previous synthetic output before each invocation; require exit code zero, a freshly produced nonempty PDF with the PDF header, and the application's existing structural validation before publication. Timeouts and nonzero exits fail the measurement. Raw stdout/stderr are retained. The final output of each case remains available.

Timing distributions retain every sample, minimum, median, arithmetic mean, nearest-rank p95 and maximum. At five samples the nearest-rank p95 is the maximum. Do not interpret one short run as statistically significant; repeat on the same host under stable load and runtime settings.

## Opt-in diagnostics

```powershell
$env:OVERLAYPDF_PROFILE = '1'
try {
    dotnet ./src/OverlayPDF/bin/Release/net11.0/OverlayPDF.dll --no-template document.md
}
finally {
    Remove-Item Env:OVERLAYPDF_PROFILE
}
```

When enabled, the application writes a single line beginning `OVERLAYPDF_PROFILE ` followed by JSON (schema version 1) to standard error. Exit codes and PDF output remain unchanged. Without the flag, normal CLI execution installs no profiler. BCL ActivitySource scopes can also be observed by an interested external listener.

| Phase | Meaning |
|---|---|
| cli.run | Entire managed CLI operation, including host disposal |
| cli.configure | Host/configuration/service registration and build |
| cli.execute | Use-case execution and publication |
| markdown.render | Complete Markdown rendering and optional finalization |
| markdown.read | Source byte reading and decoding |
| markdown.preprocess | Directives, date placeholders and literal-block handling |
| markdown.to-html | Markdig pipeline, parse, headings and HTML generation |
| pdf.prepare | Inclusive CSS, destinations, writer, converter and font initialization |
| pdf.prepare-html | CSS and hidden bookmark destination anchor construction |
| pdf.create-document | PdfWriter, PdfDocument and default page geometry setup |
| pdf.configure-converter | ConverterProperties, local resource retriever, base URI and optional AcroForm setting |
| pdf.create-font-provider | FontProvider construction |
| pdf.register-standard-fonts | Standard PDF font registration |
| pdf.register-custom-fonts | Custom-font directory resolution, existence check and registration when present |
| pdf.assign-font-provider | Attach the configured font provider to converter properties |
| pdf.html-convert | pdfHTML conversion and resource failure check |
| pdf.compose / pdf.stationery | Branded Markdown composition / stationery stamping |
| pdf.finalize | Standalone PDF bookmarks and page numbers |
| pdf.stamp | Existing-PDF stamping including document closing |
| pdf.decorate-pages | Page-decoration loop: numbering only for standalone Markdown; stationery application and optional numbering for branded Markdown and existing PDFs. Excludes PDF reopen, outline generation and document closing. |
| output.atomic / output.validate / output.publish | Atomic output lifecycle, reopened PDF page count and final rename |

The listener records trace-local span IDs and parent IDs, monotonic phase durations, and process-wide managed allocation deltas from GC.GetTotalAllocatedBytes(precise: true). Root measurements begin after profiler setup and exclude report serialization. GC generation counts are collection-count deltas over the managed run. Phase timings and allocations are inclusive and can overlap; do not sum them to calculate totals. Allocation values include the profiler's own overhead and allocations by other managed threads. They do not measure retained heap, native allocations, peak RSS or GC pause time. Separate instrumented runs keep precise GC counter overhead out of the reported timing samples. Benchmark process wall time includes runtime startup; managed profile time does not.

The profile contains no document paths, content or configurable free-text tags. The synthetic benchmark reports still retain fixture paths and logs locally. Ordinary application logging remains unchanged.

## Reports and comparisons

Reports under `artifacts/performance/<run>/` contain:

- `summary.json` (schema version 2) and `summary.csv`: distributions, root/phase allocation and GC counts, observed pages, throughput, status and optional baseline deltas.
- `cases/`: deterministic input fixtures, configuration, per-run stdout/stderr, raw profile JSON and final PDF.
- `application/` and `publish.log`: isolated published Release build, or copied existing build for SkipBuild.
- Git revision, host/SDK/runtime information, selected runtime tuning, four assembly hashes, fixture and harness hashes, and normalized configuration fingerprints.

A comparison requires a successful version-2 baseline and fresh builds, matching host descriptors, SDK/runtimes, benchmark settings, runtime-tuning metadata, harness and fixture writer hashes, workload inputs/configuration and observed page counts. This checks recorded compatibility; it cannot prove the same physical CPU, system load, fonts or power configuration. Compare on the same physical host and filesystem. Old schema reports are not accepted. Median absolute and percentage deltas are informational; there is no automatic regression threshold.

## Recorded Windows baseline and repeatability

The profiling implementation in [PR #15](https://github.com/enijburg/OverlayPDF/pull/15) was validated on Windows and Ubuntu 24.04 WSL: 337/337 tests, 95.91% line coverage, 92.61% branch coverage, and all eight WSL visual scenarios matched the pinned reference. The Windows benchmark revision was `3063e6cee05b2dabb79902ffe3ba74207a64200f` (merged as `fb4f81c9fe4c560c630bf53d128f42d92bce9b87`). Both full Windows runs used 1, 10 and 100 requested sections/pages, 20 timing samples and 3 profiling samples per configuration. Each run covered 13 configurations. Keep both original summary.json reports as comparison controls. Measurements are host- and fixture-specific, not timing guarantees.

| Configuration | First median ms | Repeat median ms | First allocated MiB | Repeat allocated MiB |
|---|---:|---:|---:|---:|
| Startup | 50.2 | 43.2 | 0.00 (rounded) | 0.00 (rounded) |
| Markdown 100 | 1698.3 | 1476.8 | 221.84 | 221.75 |
| Stationery 100 | 1687.8 | 1491.1 | 248.83 | 248.74 |
| Stamp 100 | 403.1 | 395.1 | 118.93 | 118.93 |
| Rich 100 | 1726.0 | 1726.9 | 235.58 | 235.58 |

The complete 13-scenario results and phase analysis are recorded in PR #15. In the first run, 100-section Markdown HTML conversion accounted for about 70% of managed execution time (1080 ms, 136.62 MiB allocated). Preparation allocated about 21–22 MiB per conversion irrespective of section count; standalone finalization allocated 60.91 MiB and stationery stamping 87.80 MiB for their respective 100-section inputs. These are inclusive phase measurements, not allocation-stack attribution.

The second same-revision run varied from approximately 14% faster to 0.05% slower in median wall time, while all rounded non-startup allocation values varied by less than 0.7%. This is observed repeatability, not a statistically established regression budget. Prioritize reductions in managed allocations for the first page-decoration experiment, and confirm timing changes with repeated, preferably alternating, control/candidate runs on the same host and stable runtime settings. Do not select only the slower control to inflate an improvement.

## Page-rendering optimization experiment

All three renderer paths previously created a new Helvetica PdfFont for each continuation page. The document-scoped PdfPageRenderer now lazily creates the same font once per output PDF and reuses it for subsequent numbered pages. It is not a shared or static font cache: iText font resources belong to the document that writes them. No page-number font is created when there is no numbered page. The existing font settings, geometry, alignment, rotation handling, artifact marking and output publication semantics are unchanged. Repeated-document tests cover the actual emitted font reference and text in the reopened output.

The additional `pdf.decorate-pages` phase isolates the page loop from read/write setup, outlines and close. It is present once per applicable render rather than once per page to avoid sampling overhead proportional to page count. Standalone Markdown only runs the loop when page numbering is enabled; branded Markdown and existing-PDF stamping also decorate pages with stationery. The new phase has no historical baseline; compare root allocations, uninstrumented wall time and the existing inclusive parent phases against the original reports. Keep the harness and fixture writer unchanged so the schema-2 baseline comparison remains compatible. The optimization was validated in [PR #16](https://github.com/enijburg/OverlayPDF/pull/16) at `3ff95bccc8958908ea322598fb7952e635c17455`, merged as `a691d810ade285934b73946268955dc0e694d848`. All 343 tests passed on Windows and Ubuntu 24.04 WSL, with 95.93% line coverage, 92.68% branch coverage and eight exact visual matches. A full compatible Windows benchmark established the following cumulative allocation reductions against the second PR #15 control. Timing improvements still require repeated candidate measurements.

| Configuration | Prior median ms | Optimized median ms | Prior allocated MiB | Optimized allocated MiB |
|---|---:|---:|---:|---:|
| Markdown 100 | 1476.8 | 1484.2 | 221.75 | 215.68 |
| Stationery 100 | 1491.1 | 1518.8 | 248.74 | 242.68 |
| Stamp 100 | 395.1 | 366.3 | 118.93 | 112.86 |
| Rich 100 | 1726.9 | 1707.1 | 235.58 | 229.75 |

The ordinary 100-page cases save about 6 MiB each; 10-page cases save about 0.5 MiB. Rich 1 allocations increased by 0.40 MiB, mostly within HTML conversion, whose allocation-stack cause remains unestablished. Page decoration is now a small proportion of the inclusive finalization/stamping allocation cost. Retain the successful PR #16 report as the incremental control, alongside both original PR #15 controls for cumulative comparisons.

## PDF initialization investigation

The PR #16 report shows a nearly fixed 21–22 MiB allocated in `pdf.prepare` across all Markdown workloads, including 21.40 MiB of the 31.71 MiB for one section. The measured preparation cost includes first-use initialization of any libraries invoked inside that phase. It cannot yet be attributed to font loading, document construction, or a particular allocation stack.

Measure seven ordered, non-overlapping child phases under the existing inclusive `pdf.prepare` span (see phase table). Separate font-provider construction, standard registration, optional custom registration and converter assignment so they cannot mask one another. Custom-font setup includes the path-resolution and missing-directory case; it executes once per Markdown render even if no custom directory exists. Existing-PDF stamping and help-only startup must not record these phases. The profiling listener remains opt-in, with no document paths or text in phase records. Instrumentation does not change font registration order, fallback behavior, PDF writer settings, page geometry, resource retrieval, cancellation, or document lifetime.

Use the same full benchmark settings and compare with the PR #16 incremental control. The benchmark runner, fixtures and schema remain unchanged: the new child phases are additive, and have no corresponding historical measurements. Compare the inclusive parent and root metrics, not individual new phase medians against nonexistent baselines. Do not interpret small instrumentation-related allocations or timing changes as optimization gains. A profile-only focused run can locate hot phases, but is not a compatible replacement for the full control settings.

Once the child costs are known, inspect the measured expensive calls and use allocation-stack or CPU tracing if attribution remains unclear. Preserve the full standard-font set and optional configured fonts until evidence supports a semantics-preserving optimization. Never substitute a different font, omit required registration, reuse a document-bound font across documents, or alter the pinned visual reference solely for a performance result.

## Measured standard-font registration cost

[PR #17](https://github.com/enijburg/OverlayPDF/pull/17) is validated at `a874b5c92ff6eba051069afbe609666572424464`, merged as `ad6744f01fa47b2c2c42b6842583e7363f99ddbd`. All 345 tests passed on Windows and Ubuntu 24.04 WSL, with 95.96% line and 92.77% branch coverage and eight exact visual matches. A full compatible Windows benchmark against PR #16 passed (13 configurations, 260 timing and 39 profiling samples). The report is the new incremental control. Non-startup allocation differences were within 0.57%, and no material timing regression was demonstrated by the single diagnostic-only candidate run.

For single-section standalone Markdown, preparation is 151.2824 ms and 22,444,680 bytes. The standard-font registration phase alone is 110.9727 ms and 22,043,208 bytes, approximately 98.2% of preparation allocations and 66.7% of all 33,063,208 allocated bytes. Across nine Markdown workloads registration is nearly constant at about 21.02 MiB. The benchmark fixtures do not use actual custom font files, so the low custom-directory setup cost is not a measurement of custom font loading.

## Parsed standard-font program experiment

The [iText 9.8.1.1 FontProvider](https://github.com/itext/itext-dotnet/blob/9.8.1.1/itext/itext.layout/itext/layout/font/FontProvider.cs) registers standard font names through FontInfo, which obtains a descriptor. On a cache miss the [descriptor factory](https://github.com/itext/itext-dotnet/blob/9.8.1.1/itext/itext.io/itext/io/font/FontProgramDescriptorFactory.cs) constructs a full Type1Font and retains its descriptor. Creating the selected PdfFont can subsequently require parsing that font program again. The [FontSet program overload](https://github.com/itext/itext-dotnet/blob/9.8.1.1/itext/itext.layout/itext/layout/font/FontSet.cs) supports retaining an already parsed program.

StandardFontRegistration uses that public overload with FontProgramFactory's existing cache, retaining all 14 fonts in the same order as iText's name-based registration. It passes null for encoding, preserving FontProvider's default encoding selection. The FontProvider, FontSet and PdfFont objects remain fresh for each output document; there is no additional application-level static FontProgram or PdfFont cache. Custom directory registration remains after the standard fonts and uses its original code path. Cancellation is checked between standard-font registrations. A missing or corrupt built-in font resource may now surface as an explicit factory failure rather than a silently skipped descriptor; valid built-in resources must always be available.

Tests compare all 14 font descriptors and selection order with the installed library, verify that independent providers share parsed programs but not document-bound PdfFonts, exercise pre-cancellation, and compare reopened PDF text, font names and exact text positions for standard families, weight/style variants, symbol and dingbat selection, mixed-family/Unicode fallback and an additional font alias. The synthetic alias test exercises FontSet registration precedence; it does not embed an external custom font. Existing empty/missing custom-directory and pinned visual tests remain required. For actual configured TTF/OTF resources, also validate representative real documents locally with the user's licensed fonts; do not commit private font binaries.

This change does not eliminate the initial parsing of all 14 standard fonts in a fresh CLI process. It may shift work and retained memory between preparation and conversion, so compare both phases, total managed allocations, wall-clock timing and, when available, peak and retained memory. Do not equate 21.02 MiB of registration allocations with achievable savings. Fresh-process benchmarks, not the warmed process-wide iText cache in the .NET tests, establish cold behavior. The benchmark harness, fixture hashes and schema are unchanged. Keep both prior PR #15 controls, PR #16 and the PR #17 report for comparison. Further cold-registration improvements require allocation-stack evidence, not silently dropping fallback fonts.

## Validation and follow-up

Run the mandatory .NET validation and the WSL visual regression gate before merging profiler or renderer changes. Run a smoke benchmark to validate the real CLI/profile contract, then collect a baseline before changing performance-sensitive code. The Python harness tests use synthetic profiles and real lightweight child processes; they do not prove the actual renderer works.

Peak process working set/RSS, native memory, retention, GC pauses and full allocation-stack or CPU tracing remain follow-up investigations. Use the phase data to select hot paths before introducing optimizations. Do not change the pinned visual reference, coverage scope or quality floors to gain speed.
