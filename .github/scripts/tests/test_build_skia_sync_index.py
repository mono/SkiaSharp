"""Check the aw-data Skia sync index builder offline."""

import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[1] / "build-skia-sync-index.py"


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
    def test_index_points_to_newest_review_and_skips_broken_entries(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            good = root / "501"
            good.mkdir()
            write_report(good, "a" * 40 + "-" + "b" * 40, "2026-12-18T02:00:00Z", "LOW")
            write_report(good, "c" * 40 + "-" + "d" * 40, "2026-12-18T01:00:00Z", "HIGH")
            (good / "latest.json").write_text(json.dumps({"report": "stale.json"}), "utf-8")
            broken = root / "502"
            broken.mkdir()
            (broken / ("e" * 40 + "-" + "f" * 40 + ".json")).write_text("not json", "utf-8")
            (root / "notes").mkdir()

            subprocess.run([sys.executable, str(SCRIPT), str(root)], check=True, capture_output=True, text=True)

            newest = "a" * 40 + "-" + "b" * 40 + ".json"
            index = json.loads((root / "index.json").read_text("utf-8"))
            self.assertEqual({"report": newest}, json.loads((good / "latest.json").read_text("utf-8")))
            self.assertEqual(1, index["count"])
            self.assertEqual({
                "skiaPr": 501,
                "skiasharpPr": 6046,
                "upstreamBranch": "chrome/m160",
                "risk": "LOW",
                "analyzedAt": "2026-12-18T02:00:00Z",
                "skiaHead": "a" * 40,
                "skiasharpHead": "b" * 40,
                "report": newest,
                "checks": {
                    "generatedFiles": "PASS",
                    "upstreamIntegrity": None,
                    "interopIntegrity": None,
                    "depsAudit": None,
                    "companionPr": None,
                },
            }, index["items"][0])


if __name__ == "__main__":
    unittest.main()
