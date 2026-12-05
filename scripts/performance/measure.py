"""Repeatable, isolated CLI benchmarks. Requires Python 3.10+ and the .NET SDK."""

import argparse
import csv
from dataclasses import dataclass
from datetime import datetime, timezone
from hashlib import sha256
import json
import math
import os
from pathlib import Path
import platform
import shutil
import statistics
import subprocess
import sys
import time
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
VISUAL = ROOT / "scripts" / "visual-regression"
sys.path.insert(0, str(VISUAL))
from fixtures import source_operators, stationery_operators, write_pdf

PREFIX = "OVERLAYPDF_PROFILE "
KINDS = ("startup", "markdown", "stationery", "stamp", "rich")
SCHEMA = 2


@dataclass(frozen=True)
class Case:
    name: str
    kind: str
    units: int
    directory: Path
    arguments: list[str]
    output: Path | None
    inputs: dict
    configuration: dict


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def json_digest(value):
    return sha256(json.dumps(value, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def command(args, cwd, timeout=600):
    result = subprocess.run([str(a) for a in args], cwd=cwd, capture_output=True,
                            text=True, encoding="utf-8", errors="replace", timeout=timeout)
    if result.returncode:
        raise RuntimeError(f"{args[0]} returned {result.returncode}: {result.stderr or result.stdout}")
    return result.stdout.strip()


def environment(profile):
    def overridden(key):
        name = key.casefold().replace("__", ":").removeprefix("dotnet_")
        return (name in ("environment", "defaulttemplate", "overlaypdf_profile", "logging", "pdfoverlayoptions")
                or name.startswith(("logging:", "pdfoverlayoptions:")))
    env = {key: value for key, value in os.environ.items() if not overridden(key)}
    env.update(DOTNET_ENVIRONMENT="Production", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    if profile:
        env["OVERLAYPDF_PROFILE"] = "1"
    return env


def create_case(root, kind, units):
    name = "startup" if kind == "startup" else f"{kind}-{units:04d}"
    directory = root / name
    directory.mkdir(parents=True)
    settings = {
        "TemplateDirectory": "", "FirstPageTemplate": "", "ContinuationPageTemplate": "",
        "FontsDirectory": "", "DefaultFontFamily": "Helvetica", "FirstPageTopMarginPoints": 78,
        "FirstPageBottomMarginPoints": 60, "ContinuationTopMarginPoints": 78,
        "ContinuationBottomMarginPoints": 60, "LeftMarginPoints": 54, "RightMarginPoints": 54,
        "AddPageNumbers": True, "PageNumberAlignment": "Right",
        "ExistingPdfTemplateFit": "RequireMatchingPageGeometry",
    }
    if kind == "startup":
        args, output = ["--help"], None
    else:
        branded = kind in ("stationery", "stamp")
        if branded:
            for first, filename in ((True, "first.pdf"), (False, "continuation.pdf")):
                write_pdf(directory / filename, [stationery_operators(595, 842, first)])
            settings.update(TemplateDirectory=str(directory), FirstPageTemplate="first.pdf",
                            ContinuationPageTemplate="continuation.pdf")
        if kind == "stamp":
            source = directory / "source.pdf"
            write_pdf(source, [source_operators(i) for i in range(1, units + 1)])
        else:
            source = directory / "source.md"
            sections = []
            for i in range(1, units + 1):
                sections.append(f"# Section {i:04d}\n\nDeterministic rendering benchmark: caf\u00e9.\n\n"
                                f"| Key | Value |\n| --- | --- |\n| Section | {i} |\n")
            if kind == "rich":
                # Add a fixed rich-content section, independent of the requested section count.
                sections.append((VISUAL / "fixtures" / "diagrams-forms.md").read_text(encoding="utf-8")
                                + "\n\n![Synthetic image](sample.svg)\n")
                shutil.copyfile(VISUAL / "fixtures" / "sample.svg", directory / "sample.svg")
            source.write_bytes("\n----\n\n".join(sections).encode("utf-8"))
        args = (["--template", "performance"] if branded else ["--no-template"]) + [str(source)]
        output = directory / ("source_performance.pdf" if branded else "source_no-template.pdf")
    configuration = {"Logging": {"LogLevel": {"Default": "Warning"}}, "DefaultTemplate": "performance",
                     "PdfOverlayOptions": {"performance": settings, "no_template": dict(settings)}}
    inputs = {path.name: {"bytes": path.stat().st_size, "sha256": digest(path)}
              for path in sorted(directory.iterdir()) if path.is_file()}
    return Case(name, kind, units, directory, args, output, inputs, configuration)


def numeric(value):
    return type(value) in (int, float) and math.isfinite(value) and value >= 0


def distribution(samples):
    if not samples or not all(numeric(value) for value in samples):
        raise ValueError("Measurements must be nonempty, finite and nonnegative.")
    ordered = sorted(samples)
    return {"minimum": ordered[0], "median": statistics.median(ordered),
            "p95": ordered[math.ceil(0.95 * len(ordered)) - 1], "maximum": ordered[-1],
            "mean": statistics.mean(ordered), "samples": samples}


def phase_paths(profile):
    root = profile["rootSpanId"]
    phases = profile["phases"]
    paths = {root: ""}
    result = {}
    for phase in phases:
        key, parent, name = phase["id"], phase["parentId"], phase["name"]
        if key in paths or parent not in paths or not isinstance(name, str) or not name:
            raise ValueError("Invalid phase hierarchy or duplicate span ID.")
        path = f"{paths[parent]}/{name}".lstrip("/")
        if path in result:
            raise ValueError(f"Duplicate phase path: {path}")
        paths[key] = path
        result[path] = phase
    return result


def parse_profile(stderr, case):
    records = [line[len(PREFIX):] for line in stderr.splitlines() if line.startswith(PREFIX)]
    if len(records) != 1:
        raise ValueError(f"Expected exactly one profile, found {len(records)}.")
    profile = json.loads(records[0])
    if profile.get("schemaVersion") != 1 or profile.get("exitCode") != 0:
        raise ValueError("Invalid profile schema or exit code.")
    for key in ("elapsedMilliseconds", "managedAllocatedBytes", "gen0Collections", "gen1Collections", "gen2Collections"):
        if not numeric(profile.get(key)):
            raise ValueError(f"Invalid profile metric: {key}")
    paths = phase_paths(profile)
    if "cli.run" not in paths:
        raise ValueError("Missing CLI phase.")
    names = {phase["name"] for phase in paths.values()}
    for phase in paths.values():
        for key in ("startMilliseconds", "elapsedMilliseconds", "managedAllocatedBytes"):
            if not numeric(phase.get(key)):
                raise ValueError(f"Invalid phase metric: {key}")
    if case.kind == "startup":
        if names != {"cli.run"}:
            raise ValueError("Unexpected rendering during startup benchmark.")
        return profile, None
    required = {"cli.configure", "cli.execute", "output.atomic", "output.validate", "output.publish"}
    if case.kind == "stamp":
        required.add("pdf.stamp")
    else:
        required.update(("markdown.render", "markdown.read", "markdown.preprocess", "markdown.to-html",
                         "pdf.prepare", "pdf.html-convert", "pdf.stationery" if case.kind == "stationery" else "pdf.finalize"))
    if not required <= names:
        raise ValueError(f"Missing required phases: {sorted(required - names)}")
    final = paths.get("cli.run/cli.execute/output.atomic/output.validate")
    pages = final.get("pdfPages") if final else None
    if type(pages) is not int or pages < case.units or (case.kind == "stamp" and pages != case.units):
        raise ValueError(f"Invalid final page count: {pages}")
    return profile, pages


def invoke(argv, case, label, timeout, profile=False):
    # Delete any previous output before starting the timer: a stale file can never satisfy a run.
    if case.output is not None:
        case.output.unlink(missing_ok=True)
    started = time.perf_counter_ns()
    try:
        result = subprocess.run([str(arg) for arg in argv], cwd=case.directory, env=environment(profile),
                                capture_output=True, timeout=timeout)
    except subprocess.TimeoutExpired as error:
        (case.directory / f"{label}.stdout.log").write_bytes(error.stdout or b"")
        (case.directory / f"{label}.stderr.log").write_bytes(error.stderr or b"")
        raise RuntimeError(f"{case.name}/{label}: timed out after {timeout} seconds.") from error
    elapsed = (time.perf_counter_ns() - started) / 1_000_000
    (case.directory / f"{label}.stdout.log").write_bytes(result.stdout)
    (case.directory / f"{label}.stderr.log").write_bytes(result.stderr)
    if result.returncode:
        raise RuntimeError(f"{case.name}/{label}: CLI returned {result.returncode}.")
    size = None
    if case.output is not None:
        if not case.output.is_file() or case.output.stat().st_size == 0:
            raise RuntimeError(f"{case.name}/{label}: CLI did not publish a nonempty PDF.")
        size = case.output.stat().st_size
        with case.output.open("rb") as stream:
            if stream.read(5) != b"%PDF-":
                raise RuntimeError(f"{case.name}/{label}: output is not a PDF.")
    stderr = result.stderr.decode("utf-8", errors="replace")
    if profile:
        record, pages = parse_profile(stderr, case)
        write_json(case.directory / f"{label}.profile.json", record)
    else:
        if any(line.startswith(PREFIX) for line in stderr.splitlines()):
            raise RuntimeError("Unexpected profiling output during an uninstrumented run.")
        record, pages = None, None
    return {"wallMilliseconds": elapsed, "outputBytes": size, "pages": pages, "profile": record}


def summarize(case, timing, profiled):
    result = {"name": case.name, "kind": case.kind, "requestedUnits": case.units,
              "unit": "pages" if case.kind == "stamp" else "invocations" if case.kind == "startup" else "sections",
              "inputs": case.inputs, "configurationHash": configuration_hash(case)}
    if timing:
        result["timingMilliseconds"] = distribution([sample["wallMilliseconds"] for sample in timing])
        result["timingOutputBytes"] = [sample["outputBytes"] for sample in timing]
    if profiled:
        profiles = [sample["profile"] for sample in profiled]
        pages = {sample["pages"] for sample in profiled}
        if len(pages) != 1:
            raise ValueError(f"{case.name}: inconsistent page counts in profile samples.")
        result["observedPages"] = next(iter(pages))
        result["profiledWallMilliseconds"] = distribution([sample["wallMilliseconds"] for sample in profiled])
        result["profile"] = {key: distribution([profile[key] for profile in profiles])
                             for key in ("elapsedMilliseconds", "managedAllocatedBytes", "gen0Collections", "gen1Collections", "gen2Collections")}
        paths = [phase_paths(profile) for profile in profiles]
        if any(path.keys() != paths[0].keys() for path in paths[1:]):
            raise ValueError(f"{case.name}: inconsistent phase paths across profile samples.")
        result["phases"] = {name: {key: distribution([path[name][key] for path in paths])
                                  for key in ("elapsedMilliseconds", "managedAllocatedBytes")}
                            for name in paths[0]}
        if timing and result["observedPages"] is not None:
            result["pagesPerSecond"] = result["observedPages"] * 1000 / result["timingMilliseconds"]["median"]
    return result


def configuration_hash(case):
    config = json.loads(json.dumps(case.configuration))
    for options in config["PdfOverlayOptions"].values():
        if options["TemplateDirectory"]:
            options["TemplateDirectory"] = "<fixture-directory>"
    return json_digest(config)


def compare_baseline(baseline, candidate):
    if baseline.get("schemaVersion") != SCHEMA or baseline.get("status") != "passed":
        raise ValueError("Baseline must be a successful report with the current schema.")
    if baseline.get("buildMode") != "publish" or candidate.get("buildMode") != "publish":
        raise ValueError("Baseline comparison requires fresh builds, not --skip-build.")
    for key in ("host", "sdk", "runtimes", "settings", "runtimeTuning", "fixtureWriterSha256", "harnessSha256"):
        if baseline.get(key) != candidate.get(key):
            raise ValueError(f"Incompatible baseline: {key} differs.")
    before = {case["name"]: case for case in baseline["scenarios"]}
    if before.keys() != {case["name"] for case in candidate["scenarios"]}:
        raise ValueError("Incompatible baseline: scenarios differ.")
    comparisons = []
    for case in candidate["scenarios"]:
        previous = before[case["name"]]
        for key in ("kind", "requestedUnits", "inputs", "configurationHash", "observedPages"):
            if previous.get(key) != case.get(key):
                raise ValueError(f"Incompatible baseline: {case['name']} {key} differs.")
        comparison = {"name": case["name"]}
        metrics = (("timingMilliseconds", previous.get("timingMilliseconds"), case.get("timingMilliseconds")),
                   ("managedAllocatedBytes", previous.get("profile", {}).get("managedAllocatedBytes"),
                    case.get("profile", {}).get("managedAllocatedBytes")))
        for key, old, new in metrics:
            if old is not None and new is not None:
                a, b = old["median"], new["median"]
                comparison[key] = {"baselineMedian": a, "candidateMedian": b, "delta": b - a,
                                   "deltaPercent": (b - a) * 100 / a if a else None}
        comparisons.append(comparison)
    return {"baselineRevision": baseline["revision"], "scenarios": comparisons}


def write_csv(directory, scenarios):
    with (directory / "summary.csv").open("w", encoding="utf-8", newline="") as stream:
        fields = ["name", "kind", "requestedUnits", "observedPages", "medianMilliseconds", "p95Milliseconds",
                  "pagesPerSecond", "medianManagedAllocatedBytes"]
        writer = csv.DictWriter(stream, fieldnames=fields)
        writer.writeheader()
        for case in scenarios:
            writer.writerow({"name": case["name"], "kind": case["kind"], "requestedUnits": case["requestedUnits"],
                             "observedPages": case.get("observedPages"),
                             "medianMilliseconds": case.get("timingMilliseconds", {}).get("median"),
                             "p95Milliseconds": case.get("timingMilliseconds", {}).get("p95"),
                             "pagesPerSecond": case.get("pagesPerSecond"),
                             "medianManagedAllocatedBytes": case.get("profile", {}).get("managedAllocatedBytes", {}).get("median")})


def measure(args, directory):
    directory.mkdir(parents=True, exist_ok=False)
    report = {"schemaVersion": SCHEMA, "status": "error", "scenarios": [],
              "settings": {"sections": sorted(set(args.sections)), "profiles": sorted(set(args.profiles)),
                           "iterations": args.iterations, "profileIterations": args.profile_iterations,
                           "warmups": args.warmups, "mode": args.mode, "timeoutSeconds": args.timeout},
              "buildMode": "existing-release-output" if args.skip_build else "publish",
              "host": {"platform": platform.platform(), "machine": platform.machine(), "processor": platform.processor(),
                       "logicalProcessors": os.cpu_count(), "python": platform.python_version()},
              "runtimeTuning": {key: value for key, value in sorted(os.environ.items())
                                if key.lower().startswith(("dotnet_gc", "complus_gc", "dotnet_tiered", "complus_tiered",
                                                           "dotnet_readytorun", "complus_readytorun"))}}
    try:
        if command(["git", "status", "--porcelain=v1", "--untracked-files=normal"], ROOT):
            raise RuntimeError("Benchmark requires a clean committed checkout.")
        report["revision"] = command(["git", "rev-parse", "HEAD"], ROOT)
        report["sdk"] = command(["dotnet", "--version"], ROOT)
        report["runtimes"] = command(["dotnet", "--list-runtimes"], ROOT)
        published = directory / "application"
        if args.skip_build:
            if args.baseline:
                raise ValueError("--skip-build cannot be used with baseline comparison.")
            shutil.copytree(ROOT / "src" / "OverlayPDF" / "bin" / "Release" / "net11.0", published)
        else:
            build = subprocess.run(["dotnet", "publish", "src/OverlayPDF/OverlayPDF.csproj", "-c", "Release",
                                    "--self-contained", "false", "--nologo", "-o", str(published)],
                                   cwd=ROOT, capture_output=True, timeout=600)
            (directory / "publish.log").write_bytes(build.stdout + build.stderr)
            if build.returncode:
                raise RuntimeError("Benchmark publish failed; see publish.log.")
        dll = published / "OverlayPDF.dll"
        report["assemblyHashes"] = {name: digest(published / name) for name in (
            "OverlayPDF.dll", "OverlayPDF.Domain.dll", "OverlayPDF.Application.dll", "OverlayPDF.Infrastructure.dll")}
        report["harnessSha256"] = digest(Path(__file__))
        report["fixtureWriterSha256"] = digest(VISUAL / "fixtures.py")
        for kind in KINDS:
            if kind not in args.profiles:
                continue
            for units in ([1] if kind == "startup" else sorted(set(args.sections))):
                case = create_case(directory / "cases", kind, units)
                write_json(published / "appsettings.json", case.configuration)
                write_json(case.directory / "configuration.json", case.configuration)
                argv = ["dotnet", dll, *case.arguments]
                for i in range(args.warmups):
                    invoke(argv, case, f"warmup-{i + 1:03d}", args.timeout)
                timing = [invoke(argv, case, f"timing-{i + 1:03d}", args.timeout)
                          for i in range(args.iterations)] if args.mode in ("timing", "both") else []
                profiled = [invoke(argv, case, f"profile-{i + 1:03d}", args.timeout, profile=True)
                            for i in range(args.profile_iterations)] if args.mode in ("profile", "both") else []
                summary = summarize(case, timing, profiled)
                report["scenarios"].append(summary)
                median = summary.get("timingMilliseconds", {}).get("median")
                print(f"{case.name}: median {median:.1f} ms" if median is not None else f"{case.name}: profiled", flush=True)
        if args.baseline:
            report["comparison"] = compare_baseline(json.loads(args.baseline.read_text(encoding="utf-8")), report)
        report["status"] = "passed"
    except (OSError, ValueError, RuntimeError, KeyError, TypeError, subprocess.SubprocessError) as error:
        report["error"] = str(error)
        print(f"Performance measurement failed: {error}", file=sys.stderr)
    finally:
        write_json(directory / "summary.json", report)
        write_csv(directory, report["scenarios"])
        print("\n=== COPY START: RUN SUMMARY ===")
        print(f"OverlayPDF performance {report['status'].upper()} | {report.get('revision', 'unknown revision')}")
        for case in report["scenarios"]:
            timing = case.get("timingMilliseconds", {})
            allocated = case.get("profile", {}).get("managedAllocatedBytes", {})
            wall = f"median {timing['median']:.1f} ms; p95 {timing['p95']:.1f} ms" if timing else "profile only"
            memory = f"; managed allocation {allocated['median'] / 1048576:.2f} MiB" if allocated else ""
            rate = f"; {case['pagesPerSecond']:.1f} pages/s" if "pagesPerSecond" in case else ""
            print(f"{case['name']}: {wall}{memory}{rate}")
        if report.get("error"):
            print(f"Error: {report['error']}")
        print(f"Performance reports: {directory}")
        print("=== COPY END: RUN SUMMARY ===")
    return 0 if report["status"] == "passed" else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sections", nargs="+", type=int, default=[1, 10, 100])
    parser.add_argument("--profiles", nargs="+", choices=KINDS, default=list(KINDS))
    parser.add_argument("--iterations", type=int, default=5)
    parser.add_argument("--profile-iterations", type=int, default=2)
    parser.add_argument("--warmups", type=int, default=1)
    parser.add_argument("--mode", choices=("timing", "profile", "both"), default="both")
    parser.add_argument("--timeout", type=int, default=300)
    parser.add_argument("--skip-build", action="store_true")
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if not (all(1 <= n <= 1000 for n in args.sections) and 1 <= args.iterations <= 100
            and 1 <= args.profile_iterations <= 100 and 0 <= args.warmups <= 10 and 1 <= args.timeout <= 3600):
        parser.error("Invalid section counts, iteration counts, warmups or timeout.")
    stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S") + "-" + uuid4().hex[:8]
    directory = (args.output or ROOT / "artifacts" / "performance" / stamp).resolve()
    return measure(args, directory)


if __name__ == "__main__":
    sys.exit(main())
