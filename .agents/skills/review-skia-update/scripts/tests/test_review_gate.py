import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from automated_review import gate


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
        title = run_title("500", "6040", *heads)
        for attempt, artifact, expired, expected in (
            (2, "aw-data-2", False, True),
            (2, "aw-data-2", True, False),
            (2, "aw-data-1", False, False),
            (2, "aw-data", False, False),
            (1, "aw-data", False, True),
        ):
            run = {"id": 1, "display_title": title, "run_attempt": attempt}
            artifacts = [{"artifacts": [{"name": artifact, "expired": expired}]}]
            with self.subTest(attempt=attempt, artifact=artifact, expired=expired), \
                    patch.dict(os.environ, {"GITHUB_REPOSITORY": "dotnet/SkiaSharp", "GITHUB_RUN_ID": "2"}), \
                    patch("automated_review.subprocess.check_output",
                          return_value=json.dumps([{"workflow_runs": [run]}])), \
                    patch("automated_review.gh_api", return_value=artifacts) as lookup:
                self.assertEqual(expected, previously_uploaded("500", "6040", *heads))
                self.assertFalse(previously_uploaded("501", "6046", *heads))
                lookup.assert_called_once()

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
