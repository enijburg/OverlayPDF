"""Test the visual harness independently of the OverlayPDF executable."""

import json
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zlib

from fixtures import SCENARIOS, prepare_case, write_pdf
from raster import Raster, compare, read_ppm, write_png
from verify import compare_documents, verify, write_report


class RasterTests(unittest.TestCase):
    def test_ppm_preserves_whitespace_pixels_and_rejects_truncation(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "page.ppm"
            pixels = b"\n \r\xff\x00\x01"
            path.write_bytes(b"P6\n2 1\n255\n" + pixels)
            self.assertEqual(Raster(2, 1, pixels), read_ppm(path))
            path.write_bytes(b"P6\n2 1\n255\n" + pixels[:-1])
            with self.assertRaises(ValueError):
                read_ppm(path)

    def test_ppm_rejects_unsupported_encoding_and_oversized_dimensions(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "page.ppm"
            for data in (b"P3\n1 1\n255\n0 0 0", b"P6\n1 1\n65535\n000000",
                         b"P6\n100000 100000\n255\n"):
                with self.subTest(data=data):
                    path.write_bytes(data)
                    with self.assertRaises(ValueError):
                        read_ppm(path)

    def test_png_contains_exact_rgb_rows(self):
        image = Raster(2, 2, bytes(range(12)))
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "page.png"
            write_png(path, image)
            data = path.read_bytes()
            self.assertEqual(b"\x89PNG\r\n\x1a\n", data[:8])
            offset = 8
            chunks = {}
            while offset < len(data):
                length = struct.unpack_from(">I", data, offset)[0]
                tag = data[offset + 4:offset + 8]
                payload = data[offset + 8:offset + 8 + length]
                crc = struct.unpack_from(">I", data, offset + 8 + length)[0]
                self.assertEqual(zlib.crc32(tag + payload), crc)
                chunks[tag] = payload
                offset += length + 12
            self.assertEqual((2, 2, 8, 2, 0, 0, 0), struct.unpack(">IIBBBBB", chunks[b"IHDR"]))
            self.assertEqual(b"\0" + image.rgb[:6] + b"\0" + image.rgb[6:], zlib.decompress(chunks[b"IDAT"]))

    def test_exact_match_has_no_difference_image(self):
        image = Raster(2, 1, b"\xff" * 6)
        result, difference = compare(image, image)
        self.assertEqual("match", result["status"])
        self.assertEqual(0, result["changedPixels"])
        self.assertIsNone(difference)

    def test_even_one_changed_pixel_is_a_failure(self):
        reference = Raster(3, 2, b"\xff" * 18)
        candidate = Raster(3, 2, b"\xff" * 12 + b"\x00\x00\x00" + b"\xff" * 3)
        result, difference = compare(reference, candidate)
        self.assertEqual("pixels-changed", result["status"])
        self.assertEqual(1, result["changedPixels"])
        self.assertEqual([1, 1, 1, 1], result["boundingBox"])
        self.assertIsNotNone(difference)
        self.assertEqual(b"\xff\x00\xff", difference.rgb[12:15])

    def test_changed_page_geometry_is_not_scaled_away(self):
        result, difference = compare(Raster(2, 1, b"\0" * 6), Raster(1, 2, b"\0" * 6))
        self.assertEqual("dimensions-changed", result["status"])
        self.assertIsNone(difference)


class HarnessTests(unittest.TestCase):
    def test_document_page_count_mismatch_is_not_ignored(self):
        image = Raster(1, 1, b"\xff" * 3)
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            missing = compare_documents([image, image], [image], root / "missing")
            extra = compare_documents([image], [image, image], root / "extra")
            self.assertEqual(["match", "missing-candidate"], [p["status"] for p in missing])
            self.assertEqual(["match", "missing-reference"], [p["status"] for p in extra])

    def test_difference_report_retains_png_and_machine_readable_status(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            pages = compare_documents([Raster(1, 1, b"\0" * 3)],
                                      [Raster(1, 1, b"\xff" * 3)], root / "differences" / "example")
            report = {"status": "failed", "scenarios": [{"name": "example", "pages": pages,
                       "status": "failed", "referencePages": 1, "candidatePages": 1}]}
            write_report(root, report)
            self.assertTrue((root / "differences" / "example" / "page-001.png").is_file())
            self.assertIn("differences/example/page-001.png", (root / "index.html").read_text(encoding="utf-8"))
            self.assertEqual(report, json.loads((root / "summary.json").read_text(encoding="utf-8")))

    def test_missing_rasterizer_fails_without_a_silent_skip(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            with patch("verify.shutil.which", side_effect=lambda name: None if name == "pdftoppm" else name):
                self.assertEqual(1, verify(root, root / "report", "Release"))
            result = json.loads((root / "report" / "summary.json").read_text(encoding="utf-8"))
            self.assertEqual("error", result["status"])
            self.assertIn("pdftoppm", result["error"])

    def test_fixture_inputs_are_identical_for_reference_and_candidate(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for scenario in SCENARIOS:
                with self.subTest(scenario=scenario.name):
                    a, b = root / "reference" / scenario.name, root / "candidate" / scenario.name
                    source_a, output_a, args_a, config_a = prepare_case(a, scenario)
                    source_b, output_b, args_b, config_b = prepare_case(b, scenario)
                    self.assertEqual(source_a.read_bytes(), source_b.read_bytes())
                    self.assertEqual(output_a.name, output_b.name)
                    self.assertEqual(args_a, args_b)
                    self.assertEqual(
                        {file.name: file.read_bytes() for file in a.iterdir() if file.name != "configuration.json"},
                        {file.name: file.read_bytes() for file in b.iterdir() if file.name != "configuration.json"},
                    )
                    for config in (config_a, config_b):
                        settings = next(iter(config["PdfOverlayOptions"].values()))
                        settings["TemplateDirectory"] = ""
                    self.assertEqual(config_a, config_b)

    def test_real_rasterizer_detects_one_point_translation_and_rotation(self):
        # This suite is part of the opt-in visual gate; Poppler is required, not skipped.
        self.assertIsNotNone(shutil.which("pdftoppm"), "Install Poppler before running visual validation.")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)

            def render(name, operators, rotation=0):
                pdf = root / f"{name}.pdf"
                write_pdf(pdf, [operators], 200, 300, rotation)
                subprocess.run(["pdftoppm", "-r", "144", "-cropbox", str(pdf), str(root / name)],
                               check=True, capture_output=True, timeout=30)
                images = list(root.glob(f"{name}-*.ppm"))
                self.assertEqual(1, len(images))
                return read_ppm(images[0])

            original = render("original", "0 0 0 rg 20 30 40 50 re f")
            same = render("same", "0 0 0 rg 20 30 40 50 re f")
            translated = render("translated", "0 0 0 rg 21 30 40 50 re f")
            rotated = render("rotated", "0 0 0 rg 20 30 40 50 re f", 90)
            self.assertEqual((400, 600), (original.width, original.height))
            self.assertEqual("match", compare(original, same)[0]["status"])
            self.assertEqual("pixels-changed", compare(original, translated)[0]["status"])
            self.assertEqual("dimensions-changed", compare(original, rotated)[0]["status"])


if __name__ == "__main__":
    unittest.main()
