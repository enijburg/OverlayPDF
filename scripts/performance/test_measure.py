"""Deterministic tests for benchmark methodology; no application or SDK needed."""

import copy
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from measure import (KINDS, PREFIX, SCHEMA, compare_baseline, configuration_hash, create_case,
                     distribution, environment, invoke, parse_profile, phase_paths, summarize)


def profile_for(case):
    root = "root"
    phases = []

    def add(name, parent, pages=None):
        key = str(len(phases) + 1)
        phase = {"name": name, "id": key, "parentId": parent, "startMilliseconds": 0,
                 "elapsedMilliseconds": 1, "managedAllocatedBytes": 10}
        if pages is not None:
            phase["pdfPages"] = pages
        phases.append(phase)
        return key

    cli = add("cli.run", root)
    if case.kind != "startup":
        add("cli.configure", cli)
        execute = add("cli.execute", cli)
        atomic = add("output.atomic", execute)
        if case.kind == "stamp":
            add("pdf.stamp", atomic)
        else:
            compose = add("pdf.compose", atomic) if case.kind == "stationery" else atomic
            render = add("markdown.render", compose)
            for name in ("markdown.read", "markdown.preprocess", "markdown.to-html", "pdf.prepare", "pdf.html-convert"):
                add(name, render)
            if case.kind == "stationery":
                add("pdf.stationery", compose)
            else:
                finalize = add("pdf.finalize", render)
                inner = add("output.atomic", finalize)
                add("output.validate", inner, case.units)
                add("output.publish", inner)
        add("output.validate", atomic, case.units)
        add("output.publish", atomic)
    return {"schemaVersion": 1, "exitCode": 0, "rootSpanId": root, "elapsedMilliseconds": 5,
            "managedAllocatedBytes": 100, "gen0Collections": 1, "gen1Collections": 0,
            "gen2Collections": 0, "phases": phases}


def record(profile):
    return PREFIX + json.dumps(profile) + "\n"


class MeasurementTests(unittest.TestCase):
    def test_distribution_retains_samples_and_uses_nearest_rank_p95(self):
        values = [10, 4, 8, 2]
        stats = distribution(values)
        self.assertEqual((2, 6, 10, 10), tuple(stats[key] for key in ("minimum", "median", "p95", "maximum")))
        self.assertEqual(values, stats["samples"])
        for invalid in ([], [-1], [float("nan")], [float("inf")], [True]):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                distribution(invalid)

    def test_all_fixtures_are_deterministic_and_configuration_paths_are_normalized(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for kind in KINDS:
                with self.subTest(kind=kind):
                    left = create_case(root / "left", kind, 2)
                    right = create_case(root / "right", kind, 2)
                    self.assertEqual(left.inputs, right.inputs)
                    self.assertEqual(configuration_hash(left), configuration_hash(right))
                    profile, pages = parse_profile(record(profile_for(left)), left)
                    self.assertEqual(None if kind == "startup" else 2, pages)
                    self.assertEqual(0, profile["exitCode"])

    def test_environment_removes_document_overrides_and_disables_profile_by_default(self):
        with patch.dict("os.environ", {"OVERLAYPDF_PROFILE": "1", "Logging__LogLevel__Default": "Debug",
                                        "DOTNET_PdfOverlayOptions__DefaultFontFamily": "Bad", "COMPlus_gcServer": "1"}, clear=True):
            # Windows os.environ canonicalizes keys to uppercase; POSIX preserves spelling.
            env = {key.casefold(): value for key, value in environment(False).items()}
            self.assertNotIn("overlaypdf_profile", env)
            self.assertNotIn("logging__loglevel__default", env)
            self.assertNotIn("dotnet_pdfoverlayoptions__defaultfontfamily", env)
            self.assertEqual("1", env["complus_gcserver"])
            self.assertEqual("1", environment(True)["OVERLAYPDF_PROFILE"])

    def test_environment_preserves_uppercase_runtime_settings_and_filters_uppercase_overrides(self):
        # Exercise Windows-style keys on POSIX as well as on Windows.
        with patch.dict("os.environ", {"OVERLAYPDF_PROFILE": "1", "LOGGING__LOGLEVEL__DEFAULT": "Debug",
                                        "DOTNET_PDFOVERLAYOPTIONS__DEFAULTFONTFAMILY": "Bad", "COMPLUS_GCSERVER": "1"}, clear=True):
            env = environment(False)
            self.assertEqual({"COMPLUS_GCSERVER": "1", "DOTNET_ENVIRONMENT": "Production",
                              "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}, env)
            self.assertEqual(dict(env, OVERLAYPDF_PROFILE="1"), environment(True))

    def test_profile_requires_one_valid_record_and_all_expected_phases(self):
        with tempfile.TemporaryDirectory() as temp:
            case = create_case(Path(temp), "stamp", 2)
            valid = profile_for(case)
            invalid_page = copy.deepcopy(valid)
            invalid_page["phases"][-2]["pdfPages"] = 1
            missing_phase = copy.deepcopy(valid)
            missing_phase["phases"].pop(-1)
            invalid_metric = dict(valid, managedAllocatedBytes=-1)
            for text in ("", record(valid) * 2, PREFIX + "{", record(invalid_page), record(missing_phase), record(invalid_metric)):
                with self.subTest(text=text[:60]), self.assertRaises(ValueError):
                    parse_profile(text, case)

    def test_nested_atomic_validation_does_not_replace_final_page_count(self):
        with tempfile.TemporaryDirectory() as temp:
            case = create_case(Path(temp), "markdown", 2)
            profile = profile_for(case)
            for phase in profile["phases"]:
                if phase["name"] == "output.validate":
                    phase["pdfPages"] = 7
                    break
            result, pages = parse_profile(record(profile), case)
            self.assertEqual(2, pages)
            self.assertEqual(2, sum(path.endswith("/output.validate") for path in phase_paths(result)))

    def test_invalid_span_hierarchy_is_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            case = create_case(Path(temp), "startup", 1)
            profile = profile_for(case)
            profile["phases"][0]["parentId"] = "missing"
            with self.assertRaises(ValueError):
                parse_profile(record(profile), case)

    def test_real_child_process_cannot_pass_with_stale_output(self):
        with tempfile.TemporaryDirectory() as temp:
            case = create_case(Path(temp), "markdown", 1)
            case.output.write_bytes(b"%PDF-old")
            with self.assertRaisesRegex(RuntimeError, "did not publish"):
                invoke([sys.executable, "-c", "pass"], case, "stale", 10)
            self.assertFalse(case.output.exists())
            script = f"from pathlib import Path; Path({str(case.output)!r}).write_bytes(b'%PDF-new')"
            sample = invoke([sys.executable, "-c", script], case, "fresh", 10)
            self.assertEqual(8, sample["outputBytes"])
            self.assertIsNone(sample["profile"])
            self.assertTrue((case.directory / "fresh.stdout.log").exists())

    def test_child_failure_and_timeout_preserve_diagnostics(self):
        with tempfile.TemporaryDirectory() as temp:
            case = create_case(Path(temp), "startup", 1)
            with self.assertRaisesRegex(RuntimeError, "returned 3"):
                invoke([sys.executable, "-c", "import sys; print('failure', file=sys.stderr); sys.exit(3)"], case, "failed", 10)
            self.assertIn(b"failure", (case.directory / "failed.stderr.log").read_bytes())
            with patch("measure.subprocess.run", side_effect=subprocess.TimeoutExpired("dotnet", 1, output=b"partial", stderr=b"error")):
                with self.assertRaisesRegex(RuntimeError, "timed out"):
                    invoke(["dotnet"], case, "timeout", 1)
            self.assertEqual(b"partial", (case.directory / "timeout.stdout.log").read_bytes())
            self.assertEqual(b"error", (case.directory / "timeout.stderr.log").read_bytes())

    def test_summary_separates_timing_and_profile_and_compares_compatible_baselines(self):
        with tempfile.TemporaryDirectory() as temp:
            case = create_case(Path(temp), "stamp", 2)
            timing = [{"wallMilliseconds": 10, "outputBytes": 50}]
            profiled = [{"wallMilliseconds": 30, "pages": 2, "profile": profile_for(case)}]
            summary = summarize(case, timing, profiled)
            self.assertEqual(10, summary["timingMilliseconds"]["median"])
            self.assertEqual(30, summary["profiledWallMilliseconds"]["median"])
            self.assertEqual(100, summary["profile"]["managedAllocatedBytes"]["median"])
            self.assertEqual(200, summary["pagesPerSecond"])
            baseline = {"schemaVersion": SCHEMA, "status": "passed", "buildMode": "publish",
                        "revision": "old", "host": {"machine": "x64"}, "scenarios": [summary]}
            candidate = copy.deepcopy(baseline)
            candidate["revision"] = "new"
            candidate["scenarios"][0]["timingMilliseconds"]["median"] = 8
            comparison = compare_baseline(baseline, candidate)
            self.assertEqual(-20, comparison["scenarios"][0]["timingMilliseconds"]["deltaPercent"])
            candidate["host"]["machine"] = "arm64"
            with self.assertRaisesRegex(ValueError, "host differs"):
                compare_baseline(baseline, candidate)
            candidate = copy.deepcopy(baseline)
            candidate["scenarios"][0]["configurationHash"] = "changed"
            with self.assertRaisesRegex(ValueError, "configurationHash differs"):
                compare_baseline(baseline, candidate)
            candidate["buildMode"] = "existing-release-output"
            with self.assertRaisesRegex(ValueError, "fresh builds"):
                compare_baseline(baseline, candidate)


if __name__ == "__main__":
    unittest.main()
