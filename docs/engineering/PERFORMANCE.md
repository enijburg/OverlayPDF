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
| pdf.prepare | CSS, destinations, writer, converter and fonts |
| pdf.html-convert | pdfHTML conversion and resource failure check |
| pdf.compose / pdf.stationery | Branded Markdown composition / stationery stamping |
| pdf.finalize | Standalone PDF bookmarks and page numbers |
| pdf.stamp | Existing-PDF stamping including document closing |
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

## Validation and follow-up

Run the mandatory .NET validation and the WSL visual regression gate before merging profiler or renderer changes. Run a smoke benchmark to validate the real CLI/profile contract, then collect a baseline before changing performance-sensitive code. The Python harness tests use synthetic profiles and real lightweight child processes; they do not prove the actual renderer works.

Peak process working set/RSS, native memory, retention, GC pauses and full allocation-stack or CPU tracing remain follow-up investigations. Use the phase data to select hot paths before introducing optimizations. Do not change the pinned visual reference, coverage scope or quality floors to gain speed.
