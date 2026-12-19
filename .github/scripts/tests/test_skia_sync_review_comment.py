"""Test the CI-owned Skia sync review comment publisher."""

import contextlib
import io
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[3]
SKILL_SCRIPTS = ROOT / ".agents/skills/review-skia-update/scripts"
sys.path.insert(0, str(ROOT / ".github/scripts"))
sys.path.insert(0, str(SKILL_SCRIPTS))

from skia_sync_review_comment import CHECKS, MARKER, comment_body, post_comment


def review(risk, summary, analyzed_at="2026-04-04T12:00:00Z"):
    return {
        "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 99, "analyzedAt": analyzed_at,
                 "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
        "summary": summary,
        "riskAssessment": risk,
        **{key: {"status": "PASS"} for key in CHECKS},
    }


class SkiaSyncReviewCommentTests(unittest.TestCase):
    def test_comment_shows_risk_checks_and_inert_summary(self):
        report = review("LOW", "Bindings match. Ask @someone about #12 at https://evil.example <b>now</b>.")
        report["companionPr"]["status"] = "REVIEW_REQUIRED"
        body = comment_body(report)

        self.assertIn(f"?pr=1234&skia={'a' * 40}&skiasharp={'b' * 40}", body)
        self.assertIn("Skia sync review: LOW risk", body)
        self.assertIn("| Generated files | ✅ Pass |", body)
        self.assertIn("| Companion PR | 🔍 Review required |", body)
        self.assertIn("Bindings match", body)
        for active in ("@someone", "#12", "https://evil", "<b>"):
            self.assertNotIn(active, body)

    def test_summary_markdown_is_literal(self):
        body = comment_body(review("LOW", "See [open](//example.com) and ![x](//img) or `code` and *bold*."))

        for active in ("[open](", "![x](", "`code`", "*bold*"):
            self.assertNotIn(active, body)
        self.assertIn("Advisory only", body)

    def test_preview_writes_summary_without_calling_github(self):
        report = review("LOW", "Preview text for the job summary.")
        with tempfile.TemporaryDirectory() as directory:
            summary = Path(directory) / "summary.md"
            with patch("skia_sync_review_comment.read_review", return_value=report), \
                    patch("skia_sync_review_comment.is_current") as is_current, \
                    patch("skia_sync_review_comment.api") as api, \
                    patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": str(summary)}), \
                    contextlib.redirect_stdout(io.StringIO()):
                post_comment(Path("artifact"), preview=True)
            self.assertIn("Preview text for the job summary.", summary.read_text("utf-8"))
        api.assert_not_called()
        is_current.assert_not_called()

    def test_posts_and_patches_only_after_rechecking_current_heads(self):
        report = review("LOW", "Summary for the current pair.")
        source = Path("artifact")
        bot = "github-actions[bot]"
        new_body = comment_body(report)
        for comments, current_results, expected in (
            ([], [True, True], ["POST"]),
            ([{"id": 7, "user": {"login": "someone"}, "body": MARKER}], [True, True], ["POST"]),
            ([{"id": 7, "user": {"login": bot}, "body": MARKER + " old"}], [True, True], ["PATCH"]),
            ([{"id": 7, "user": {"login": bot}, "body": new_body}], [True], []),
            ([], [True, False], []),
        ):
            calls = []

            def api(endpoint, *args, data=None):
                calls.append((endpoint, args, data))
                return [comments] if "--paginate" in args else {}

            with patch("skia_sync_review_comment.read_review", return_value=report), \
                    patch("skia_sync_review_comment.is_current", side_effect=current_results) as is_current, \
                    patch("skia_sync_review_comment.api", side_effect=api):
                post_comment(source)
            writes = [call for call in calls if "-X" in call[1]]
            self.assertEqual(expected, [call[1][1] for call in writes])
            for endpoint, _, data in writes:
                self.assertIn("?pr=1234", data["body"])
                self.assertTrue(data["body"].startswith(MARKER))
                self.assertIn(report["summary"], data["body"])
            self.assertEqual(len(current_results), is_current.call_count)
            if expected == ["PATCH"]:
                self.assertTrue(writes[0][0].endswith("/issues/comments/7"))

    def test_older_retry_does_not_replace_newer_comment_for_same_pair(self):
        older = review("LOW", "Older report.", analyzed_at="2026-04-04T11:00:00Z")
        newer = {
            **older,
            "meta": {**older["meta"], "analyzedAt": "2026-04-04T12:00:00Z"},
        }
        existing = {
            "id": 7,
            "user": {"login": "github-actions[bot]"},
            "body": comment_body(newer),
        }
        calls = []

        def api(endpoint, *args, data=None):
            calls.append((endpoint, args, data))
            return [[existing]] if "--paginate" in args else {}

        with patch("skia_sync_review_comment.read_review", return_value=older), \
                patch("skia_sync_review_comment.is_current", return_value=True), \
                patch("skia_sync_review_comment.api", side_effect=api):
            post_comment(Path("artifact"))

        self.assertFalse(any("-X" in args for _, args, _ in calls))


if __name__ == "__main__":
    unittest.main()
