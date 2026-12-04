"""Deterministic, synthetic fixture documents; no real customer PDFs or fonts."""

from dataclasses import dataclass
from pathlib import Path
import json
import shutil

FIXTURES = Path(__file__).with_name("fixtures")


@dataclass(frozen=True)
class Scenario:
    name: str
    document: str
    stationery: bool = True
    alignment: str = "Right"
    rotation: int = 0
    scale: bool = False
    minimum_pages: int = 2


SCENARIOS = (
    Scenario("markdown-standalone", "layout.md", False),
    Scenario("markdown-stationery-left", "layout.md", alignment="Left"),
    Scenario("markdown-stationery-center", "layout.md", alignment="Center"),
    Scenario("markdown-stationery-right", "layout.md"),
    Scenario("markdown-diagrams-forms", "diagrams-forms.md"),
    Scenario("existing-pdf", "source.pdf"),
    Scenario("existing-pdf-rotated", "source.pdf", rotation=90),
    Scenario("existing-pdf-scaled", "source.pdf", scale=True),
)


def write_pdf(path: Path, streams: list[str], width=595, height=842, rotation=0):
    """Minimal independent PDF writer for controlled geometric test fixtures."""
    if not streams:
        raise ValueError("Fixture must have at least one page.")
    kids = " ".join(f"{4 + 2 * i} 0 R" for i in range(len(streams)))
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        f"<< /Type /Pages /Count {len(streams)} /Kids [{kids}] >>".encode("ascii"),
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
    ]
    for i, operators in enumerate(streams):
        objects.append(
            (f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] "
             f"/Rotate {rotation} /Resources << /Font << /F1 3 0 R >> >> "
             f"/Contents {5 + 2 * i} 0 R >>").encode("ascii")
        )
        content = operators.encode("ascii")
        objects.append(f"<< /Length {len(content)} >>\nstream\n".encode("ascii") + content + b"\nendstream")

    data = bytearray(b"%PDF-1.4\n%\xe2\xe3\xcf\xd3\n")
    offsets = []
    for i, obj in enumerate(objects, 1):
        offsets.append(len(data))
        data.extend(f"{i} 0 obj\n".encode("ascii") + obj + b"\nendobj\n")
    xref = len(data)
    data.extend(f"xref\n0 {len(objects) + 1}\n0000000000 65535 f \n".encode("ascii"))
    for offset in offsets:
        data.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    data.extend(
        f"trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode("ascii")
    )
    path.write_bytes(data)


def stationery_operators(width, height, first):
    color = "0.12 0.30 0.52" if first else "0.10 0.45 0.38"
    title = "FIRST PAGE STATIONERY" if first else "CONTINUATION STATIONERY"
    return (
        f"q {color} rg 36 {height - 42} {width - 72} 8 re f "
        f"BT /F1 10 Tf 36 {height - 27} Td ({title}) Tj ET "
        f"{color} RG 0.7 w 36 46 m {width - 36} 46 l S Q"
    )


def source_operators(page):
    return (
        f"q 0.15 0.20 0.35 rg BT /F1 19 Tf 60 705 Td (Original document - page {page}) Tj ET "
        "0.76 0.85 0.94 rg 60 560 220 100 re f "
        "0.10 0.30 0.50 RG 1.5 w 60 560 220 100 re S "
        "0 0 0 rg BT /F1 12 Tf 72 605 Td (Source content remains unchanged.) Tj ET Q"
    )


def prepare_case(directory: Path, scenario: Scenario) -> tuple[Path, Path, list[str], dict]:
    directory.mkdir(parents=True)
    source = directory / scenario.document
    if scenario.document.endswith(".md"):
        shutil.copyfile(FIXTURES / scenario.document, source)
        shutil.copyfile(FIXTURES / "sample.svg", directory / "sample.svg")
    else:
        write_pdf(source, [source_operators(1), source_operators(2)], rotation=scenario.rotation)

    if scenario.stationery:
        width, height = (612, 792) if scenario.scale else (595, 842)
        for first, name in ((True, "first.pdf"), (False, "continuation.pdf")):
            write_pdf(directory / name, [stationery_operators(width, height, first)],
                      width, height, scenario.rotation)

    name = "visual" if scenario.stationery else "no_template"
    settings = {
        "TemplateDirectory": str(directory) if scenario.stationery else "",
        "FirstPageTemplate": "first.pdf" if scenario.stationery else "",
        "ContinuationPageTemplate": "continuation.pdf" if scenario.stationery else "",
        "FontsDirectory": "",
        "DefaultFontFamily": "Helvetica",
        "FirstPageTopMarginPoints": 78 if scenario.stationery else 48,
        "FirstPageBottomMarginPoints": 60,
        "ContinuationTopMarginPoints": 78 if scenario.stationery else 48,
        "ContinuationBottomMarginPoints": 60,
        "LeftMarginPoints": 54,
        "RightMarginPoints": 54,
        "AddPageNumbers": True,
        "PageNumberAlignment": scenario.alignment,
        "ExistingPdfTemplateFit": "ScaleTemplateToFit" if scenario.scale else "RequireMatchingPageGeometry",
    }
    config = {"Logging": {"LogLevel": {"Default": "Warning"}},
              "DefaultTemplate": name, "PdfOverlayOptions": {name: settings}}
    (directory / "configuration.json").write_text(json.dumps(config, indent=2) + "\n", encoding="utf-8")
    suffix = "visual" if scenario.stationery else "no-template"
    output = directory / f"{source.stem}_{suffix}.pdf"
    args = ["--template", "visual"] if scenario.stationery else ["--no-template"]
    return source, output, args, config
