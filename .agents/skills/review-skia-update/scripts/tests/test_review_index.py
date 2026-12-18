import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from automated_review import gate
from review_index import build_index


class ReviewIndexTests(unittest.TestCase):
    def test_index_points_each_pr_at_its_newest_review_and_skips_broken_entries(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            good = root / "501"
            good.mkdir()
            for heads, analyzed, risk in (("a" * 40 + "-" + "b" * 40, "2026-12-18T02:00:00Z", "LOW"),
                                          ("c" * 40 + "-" + "d" * 40, "2026-12-18T01:00:00Z", "HIGH")):
                (good / f"{heads}.json").write_text(json.dumps({
                    "meta": {"skiasharpPrNumber": 6046, "analyzedAt": analyzed,
                             "shas": {"prHead": heads[:40]}},
                    "riskAssessment": risk, "generatedFiles": {"status": "PASS"},
                }))
            (good / "latest.json").write_text(json.dumps({"report": "stale.json"}))
            broken = root / "502"
            broken.mkdir()
            (broken / ("e" * 40 + "-" + "f" * 40 + ".json")).write_text("not json")
            (root / "notes").mkdir()

            index = build_index(root)

            newest = "a" * 40 + "-" + "b" * 40 + ".json"
            self.assertEqual(index, json.loads((root / "index.json").read_text()))
            self.assertEqual({"report": newest}, json.loads((good / "latest.json").read_text()))
            self.assertEqual(1, index["count"])
            review = index["items"][0]
            self.assertEqual((501, 6046, "LOW", "a" * 40, newest), (
                review["skiaPr"], review["skiasharpPr"], review["risk"], review["skiaHead"], review["report"]))
            self.assertEqual("PASS", review["checks"]["generatedFiles"])
            self.assertIsNone(review["checks"]["depsAudit"])


class GateTests(unittest.TestCase):
    def test_gate_only_runs_for_a_current_unreviewed_pair(self):
        args = ["501", "6046", "a" * 40, "b" * 40]
        for current, published, uploaded, skip in (
            (False, False, False, "true"),
            (True, True, False, "true"),
            (True, False, True, "true"),
            (True, False, False, "false"),
        ):
            with tempfile.TemporaryDirectory() as temporary:
                output = Path(temporary) / "out"
                with patch.dict(os.environ, {"GITHUB_OUTPUT": str(output)}), \
                        patch("automated_review.is_current", return_value=current), \
                        patch("automated_review.published", return_value=published), \
                        patch("automated_review.previously_uploaded", return_value=uploaded):
                    gate(args)
                self.assertEqual(f"skip={skip}\n", output.read_text())

    def test_upload_dedup_distinguishes_recreated_prs_at_the_same_heads(self):
        from automated_review import previously_uploaded, run_title
        heads = ("a" * 40, "b" * 40)
        runs = json.dumps([{"workflow_runs": [{"id": 1, "display_title": run_title("500", "6040", *heads)}]}])
        artifacts = json.dumps({"artifacts": [{"expired": False}]})
        with patch.dict(os.environ, {"GITHUB_REPOSITORY": "dotnet/SkiaSharp", "GITHUB_RUN_ID": "2"}), \
                patch("automated_review.subprocess.check_output", side_effect=[runs, artifacts, runs]):
            self.assertTrue(previously_uploaded("500", "6040", *heads))
            self.assertFalse(previously_uploaded("501", "6046", *heads))

    def test_force_rereviews_a_current_pair_but_never_a_stale_one(self):
        args = ["501", "6046", "a" * 40, "b" * 40]
        for current, skip in ((True, "false"), (False, "true")):
            with tempfile.TemporaryDirectory() as temporary:
                output = Path(temporary) / "out"
                with patch.dict(os.environ, {"GITHUB_OUTPUT": str(output)}), \
                        patch("automated_review.is_current", return_value=current), \
                        patch("automated_review.published", return_value=True), \
                        patch("automated_review.previously_uploaded", return_value=True):
                    gate(args, force=True)
                self.assertEqual(f"skip={skip}\n", output.read_text())

    def test_gate_rejects_malformed_inputs(self):
        with self.assertRaises(ValueError):
            gate(["501", "6046", "main", "b" * 40])


if __name__ == "__main__":
    unittest.main()
