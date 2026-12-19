"""Check the aw-data Skia sync index builder offline."""

import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch


SCRIPT = Path(__file__).resolve().parents[1] / "build-skia-sync-index.py"
SPEC = importlib.util.spec_from_file_location("build_skia_sync_index", SCRIPT)
INDEX = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(INDEX)


def write_report(directory, heads, analyzed, risk):
    (directory / f"{heads}.json").write_text(json.dumps({
        "meta": {
            "skiaPrNumber": int(directory.name),
            "skiasharpPrNumber": 6046,
            "upstreamBranch": "chrome/m160",
            "analyzedAt": analyzed,
            "shas": {"prHead": heads[:40], "companionHead": heads[41:]},
        },
        "riskAssessment": risk,
        "generatedFiles": {"status": "PASS"},
    }), "utf-8")


class BuildSkiaSyncIndexTests(unittest.TestCase):
    def test_index_follows_promoted_pointer_and_skips_broken_entries(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            good = root / "501"
            good.mkdir()
            write_report(good, "a" * 40 + "-" + "b" * 40, "2026-12-18T02:00:00Z", "LOW")
            write_report(good, "c" * 40 + "-" + "d" * 40, "2026-12-18T03:00:00Z", "HIGH")
            (good / ("e" * 40 + "-" + "a" * 40 + ".json")).write_text("not json", "utf-8")
            selected = "a" * 40 + "-" + "b" * 40 + ".json"
            (good / "latest.json").write_text(json.dumps({"report": selected}), "utf-8")
            broken = root / "502"
            broken.mkdir()
            (broken / "latest.json").write_text(json.dumps({"report": "stale.json"}), "utf-8")
            (root / "notes").mkdir()

            subprocess.run([sys.executable, str(SCRIPT), str(root)], check=True, capture_output=True, text=True)

            index = json.loads((root / "index.json").read_text("utf-8"))
            self.assertEqual({"report": selected}, json.loads((good / "latest.json").read_text("utf-8")))
            self.assertEqual(1, index["count"])
            self.assertEqual({
                "skiaPr": 501,
                "skiasharpPr": 6046,
                "upstreamBranch": "chrome/m160",
                "risk": "LOW",
                "analyzedAt": "2026-12-18T02:00:00Z",
                "skiaHead": "a" * 40,
                "skiasharpHead": "b" * 40,
                "report": selected,
                "checks": {
                    "generatedFiles": "PASS",
                    "upstreamIntegrity": None,
                    "interopIntegrity": None,
                    "depsAudit": None,
                    "companionPr": None,
                },
            }, index["items"][0])

    def test_out_of_order_replay_cannot_replace_newer_same_pair_report(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "skia-sync"
            incoming = Path(temporary) / "artifact"
            (incoming / "501").mkdir(parents=True)
            heads = "a" * 40 + "-" + "b" * 40
            report = root / "501" / f"{heads}.json"

            for analyzed, risk, expected in (
                ("2026-12-18T00:00:00Z", "MEDIUM", "MEDIUM"),
                ("2026-12-18T01:00:00Z", "LOW", "LOW"),
                ("2026-12-18T02:00:00+02:00", "HIGH", "LOW"),
            ):
                with self.subTest(analyzed=analyzed):
                    write_report(incoming / "501", heads, analyzed, risk)
                    with patch.object(INDEX, "is_current", return_value=True):
                        INDEX.import_report(root, incoming)
                    self.assertEqual(expected, json.loads(report.read_text("utf-8"))["riskAssessment"])
                    self.assertEqual(expected, INDEX.build_index(root)["items"][0]["risk"])

    def test_late_stale_pair_is_archived_without_taking_over_latest(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "skia-sync"
            current = Path(temporary) / "current" / "501"
            stale = Path(temporary) / "stale" / "501"
            current.mkdir(parents=True)
            stale.mkdir(parents=True)
            # Only the companion head changed; the Skia head alone cannot establish freshness.
            current_pair = "a" * 40 + "-" + "b" * 40
            stale_pair = "a" * 40 + "-" + "c" * 40
            write_report(current, current_pair, "2026-12-18T01:00:00Z", "LOW")
            write_report(stale, stale_pair, "2026-12-18T02:00:00Z", "HIGH")
            live_heads = [json.dumps({"state": "open", "head": {"sha": head * 40}}) for head in "ab"]

            with patch.object(INDEX.subprocess, "check_output", side_effect=live_heads * 2):
                INDEX.import_report(root, current.parent)
                INDEX.import_report(root, stale.parent)

            archived = root / "501"
            self.assertTrue((archived / f"{stale_pair}.json").exists())
            self.assertEqual({"report": f"{current_pair}.json"},
                             json.loads((archived / "latest.json").read_text("utf-8")))
            self.assertEqual("LOW", INDEX.build_index(root)["items"][0]["risk"])

    def test_rejects_artifacts_with_more_than_one_file(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "skia-sync"
            incoming = Path(temporary) / "artifact" / "501"
            incoming.mkdir(parents=True)
            write_report(incoming, "a" * 40 + "-" + "b" * 40, "2026-12-18T01:00:00Z", "LOW")
            (incoming / "extra.json").write_text("{}", "utf-8")
            with self.assertRaisesRegex(ValueError, "exactly one regular Skia review"):
                INDEX.import_report(root, incoming.parent)
            self.assertFalse(root.exists())


if __name__ == "__main__":
    unittest.main()
