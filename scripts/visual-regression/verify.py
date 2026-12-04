"""Render an immutable reference revision and the candidate on the same host."""

import argparse
from dataclasses import asdict
from datetime import datetime, timezone
from hashlib import sha256
from html import escape
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import tempfile
from uuid import uuid4
import zipfile

from fixtures import FIXTURES, SCENARIOS, prepare_case
from raster import compare, read_ppm, write_png

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = Path(__file__).with_name("reference.json")


def run(args, cwd, log, *, env=None, timeout=600):
    completed = subprocess.run(
        [str(arg) for arg in args], cwd=cwd, env=env, stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT, encoding="utf-8", errors="replace", timeout=timeout,
        check=False,
    )
    log.write_text(completed.stdout, encoding="utf-8")
    if completed.returncode:
        raise RuntimeError(f"{args[0]} returned {completed.returncode}; see {log}")
    return completed.stdout.strip()


def cli_environment():
    # Keep the host's runtime environment but remove application configuration overrides.
    def overrides(key):
        name = key.casefold().replace("__", ":")
        name = name.removeprefix("dotnet_")
        return (name == "defaulttemplate" or name == "environment"
                or name == "pdfoverlayoptions" or name.startswith("pdfoverlayoptions:")
                or name == "logging" or name.startswith("logging:"))
    env = {key: value for key, value in os.environ.items() if not overrides(key)}
    env["DOTNET_ENVIRONMENT"] = "Production"
    env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"
    return env


def build_revision(repository, revision, work, logs, configuration):
    work.mkdir()
    archive = work / "source.zip"
    run(["git", "archive", "--format=zip", f"--output={archive}", revision],
        repository, logs / "archive.log")
    checkout = work / "source"
    checkout.mkdir()
    # Both archives come from explicitly selected commits in the local repository.
    with zipfile.ZipFile(archive) as source:
        source.extractall(checkout)
    sdk = run(["dotnet", "--version"], checkout, logs / "sdk.log")
    publish = work / "published"
    run(["dotnet", "publish", "src/OverlayPDF/OverlayPDF.csproj", "-c", configuration,
         "--self-contained", "false", "--nologo", "-o", publish],
        checkout, logs / "publish.log")
    dll = publish / "OverlayPDF.dll"
    if not dll.is_file():
        raise RuntimeError(f"Published executable not found: {dll}")
    return dll, sdk


def render_case(dll, directory, scenario, dpi, maximum_pages, work):
    source, output, args, config = prepare_case(directory, scenario)
    (dll.parent / "appsettings.json").write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")
    run(["dotnet", dll, *args, source], directory, directory / "cli.log",
        env=cli_environment(), timeout=180)
    if not output.is_file() or output.stat().st_size == 0:
        raise RuntimeError(f"CLI did not publish {output}")
    with tempfile.TemporaryDirectory(prefix="raster-", dir=work) as temporary:
        temp = Path(temporary)
        run(["pdftoppm", "-r", str(dpi), "-cropbox", "-f", "1",
             "-l", str(maximum_pages + 1), output, temp / "page"],
            directory, directory / "rasterizer.log", timeout=180)
        numbered = []
        for path in temp.glob("page-*.ppm"):
            match = re.fullmatch(r"page-([0-9]+)\.ppm", path.name)
            if match is None:
                raise RuntimeError(f"Unexpected raster filename: {path}")
            numbered.append((int(match[1]), path))
        numbered.sort()
        numbers = [number for number, _ in numbered]
        if not numbers or len(numbers) > maximum_pages or numbers != list(range(1, len(numbers) + 1)):
            raise RuntimeError(f"Missing, nonconsecutive or excessive raster pages for {scenario.name}: {numbers}")
        pages = []
        for number, path in numbered:
            raster = read_ppm(path)
            write_png(directory / f"page-{number:03d}.png", raster)
            pages.append(raster)
        return pages


def compare_documents(reference, candidate, directory):
    directory.mkdir(parents=True)
    pages = []
    for index in range(max(len(reference), len(candidate))):
        page = {"number": index + 1}
        if index >= len(reference):
            page["status"] = "missing-reference"
        elif index >= len(candidate):
            page["status"] = "missing-candidate"
        else:
            result, diff = compare(reference[index], candidate[index])
            page.update(result)
            if diff is not None:
                write_png(directory / f"page-{index + 1:03d}.png", diff)
        pages.append(page)
    return pages


def write_report(directory, report):
    (directory / "summary.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    parts = [
        '<!doctype html><meta charset="utf-8"><title>OverlayPDF visual regression</title>',
        '<style>body{font:15px system-ui;margin:2rem;color:#222}table{border-collapse:collapse;width:100%}'
        'td,th{border:1px solid #ccc;padding:.6rem;vertical-align:top}img{width:100%;max-width:320px}'
        'code{overflow-wrap:anywhere}.match{color:#17643a}.failure{color:#a12020}</style>',
        '<h1>OverlayPDF visual regression</h1>',
        f'<p>Status: <strong>{escape(report["status"])}</strong>. '
        f'Reference: <code>{escape(report.get("referenceRevision", ""))}</code><br>'
        f'Candidate: <code>{escape(report.get("candidateRevision", ""))}</code><br>'
        f'Renderer: {escape(report.get("renderer", ""))}</p>',
        '<p>Exact RGB comparison, same host. Magenta indicates changed pixels. '
        'Click an image to open its full-size version. '
        '<a href="summary.json">Machine-readable report</a>.</p>',
    ]
    if report.get("error"):
        parts.append(f'<p class="failure">{escape(report["error"])}</p>')
    for scenario in report["scenarios"]:
        name = scenario["name"]
        parts.append(f'<h2>{escape(name)}</h2><table><thead><tr><th>Page / result</th>'
                     '<th>Reference</th><th>Candidate</th><th>Difference</th></tr></thead><tbody>')
        for page in scenario["pages"]:
            number = page["number"]
            status = page["status"]
            css = "match" if status == "match" else "failure"
            detail = f'{page["changedPixels"]} changed pixels' if "changedPixels" in page else status
            parts.append(f'<tr><td class="{css}">{number}: {escape(status)}<br>{escape(detail)}</td>')
            for side in ("reference", "candidate", "differences"):
                relative = f"{side}/{name}/page-{number:03d}.png"
                if (directory / relative).is_file():
                    parts.append(f'<td><a href="{relative}"><img src="{relative}" alt="{side} page {number}"></a></td>')
                else:
                    parts.append("<td>—</td>")
            parts.append("</tr>")
        parts.append("</tbody></table>")
    (directory / "index.html").write_text("\n".join(parts) + "\n", encoding="utf-8")


def verify(repository, directory, configuration):
    directory.mkdir(parents=True, exist_ok=False)
    report = {"status": "error", "scenarios": [], "configuration": configuration,
              "platform": platform.platform(), "python": platform.python_version()}
    try:
        manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
        reference = manifest["revision"]
        dpi, maximum_pages = manifest["dpi"], manifest["maximumPages"]
        if not re.fullmatch(r"[0-9a-f]{40}", reference):
            raise ValueError("Reference must be an immutable full Git commit SHA.")
        if not 72 <= dpi <= 300 or not 1 <= maximum_pages <= 64:
            raise ValueError("Unsafe rasterizer limits in reference manifest.")
        report.update(referenceRevision=reference, dpi=dpi, maximumPages=maximum_pages)
        for executable in ("git", "dotnet", "pdftoppm"):
            if not shutil.which(executable):
                raise RuntimeError(f"Missing required executable: {executable}")
        candidate = run(["git", "rev-parse", "HEAD"], repository, directory / "candidate-revision.log")
        report["candidateRevision"] = candidate
        if run(["git", "status", "--porcelain=v1", "--untracked-files=normal"],
               repository, directory / "working-tree.log"):
            raise RuntimeError("Visual regression requires a clean committed working tree.")
        run(["git", "cat-file", "-e", reference + "^{commit}"], repository, directory / "reference-revision.log")
        report["renderer"] = run(["pdftoppm", "-v"], repository, directory / "renderer.log")
        report["fixtureHashes"] = {
            file.name: sha256(file.read_bytes()).hexdigest()
            for file in sorted(FIXTURES.iterdir()) if file.is_file()
        }

        # Native host temp directory, separate reference and candidate build products.
        with tempfile.TemporaryDirectory(prefix="overlaypdf-visual-") as temp:
            work = Path(temp)
            builds = {}
            for side, revision in (("reference", reference), ("candidate", candidate)):
                logs = directory / side
                logs.mkdir()
                dll, sdk = build_revision(repository, revision, work / side, logs, configuration)
                builds[side] = dll
                report[side + "Sdk"] = sdk

            for scenario in SCENARIOS:
                rendered = {side: render_case(dll, directory / side / scenario.name,
                            scenario, dpi, maximum_pages, work)
                            for side, dll in builds.items()}
                baseline, actual = rendered["reference"], rendered["candidate"]
                pages = compare_documents(baseline, actual, directory / "differences" / scenario.name)
                matches = (len(baseline) >= scenario.minimum_pages
                           and len(actual) >= scenario.minimum_pages
                           and all(page["status"] == "match" for page in pages))
                result = asdict(scenario) | {
                    "referencePages": len(baseline), "candidatePages": len(actual),
                    "status": "match" if matches else "failed", "pages": pages,
                }
                report["scenarios"].append(result)
                print(f'{scenario.name}: {result["status"]} ({len(baseline)} / {len(actual)} pages)', flush=True)

        report["status"] = "passed" if (
            len(report["scenarios"]) == len(SCENARIOS)
            and all(s["status"] == "match" for s in report["scenarios"])
        ) else "failed"
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError, zipfile.BadZipFile) as error:
        report["error"] = str(error)
        print(f"Visual regression error: {error}", file=sys.stderr)
    finally:
        write_report(directory, report)
        print(f"Visual report: {directory / 'index.html'}")
        print(f'Visual regression: {report["status"].upper()}')
    return 0 if report["status"] == "passed" else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--configuration", choices=("Debug", "Release"), default="Release")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S") + "-" + uuid4().hex[:8]
    directory = (args.output or ROOT / "artifacts" / "visual-regression" / stamp).resolve()
    return verify(ROOT, directory, args.configuration)


if __name__ == "__main__":
    sys.exit(main())
