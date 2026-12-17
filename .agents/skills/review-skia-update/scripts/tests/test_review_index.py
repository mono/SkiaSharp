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
    def test_index_lists_latest_reviews_and_skips_broken_entries(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            good = root / "501"
            good.mkdir()
            (good / "latest.json").write_text(json.dumps({"report": "a-b.json"}))
            (good / "a-b.json").write_text(json.dumps({
                "meta": {"skiasharpPrNumber": 6046, "upstreamBranch": None, "shas": None},
                "riskAssessment": "LOW", "generatedFiles": {"status": "PASS"},
            }))
            broken = root / "502"
            broken.mkdir()
            (broken / "latest.json").write_text(json.dumps({"report": "../escape.json"}))
            (root / "notes").mkdir()

            index = build_index(root)

            self.assertEqual(index, json.loads((root / "index.json").read_text()))
            self.assertEqual(1, index["count"])
            review = index["reviews"][0]
            self.assertEqual((501, 6046, "LOW", None), (
                review["skiaPr"], review["skiasharpPr"], review["risk"], review["skiaHead"]))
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

    def test_gate_rejects_malformed_inputs(self):
        with self.assertRaises(ValueError):
            gate(["501", "6046", "main", "b" * 40])


if __name__ == "__main__":
    unittest.main()
