"""Test the CI-owned Skia sync review comment publisher."""

import sys
import unittest
from pathlib import Path
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[3]
SKILL_SCRIPTS = ROOT / ".agents/skills/review-skia-update/scripts"
sys.path.insert(0, str(ROOT / ".github/scripts"))
sys.path.insert(0, str(SKILL_SCRIPTS))

from skia_sync_review_comment import MARKER, comment_body, post_comment


class SkiaSyncReviewCommentTests(unittest.TestCase):
    def test_comment_contains_only_fixed_copy_and_revision_link(self):
        report = {
            "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 99,
                     "analyzedAt": "2026-04-04T12:00:00Z",
                     "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
            "summary": "All generated bindings match and the dependency pins stayed the same.",
            "riskAssessment": "LOW",
        }
        body = comment_body(report)

        self.assertIn(f"?pr=1234&skia={'a' * 40}&skiasharp={'b' * 40}", body)
        self.assertIn("Automated Skia sync review is ready.", body)
        self.assertIn("analyzedAt", body)
        self.assertNotIn(report["summary"], body)
        self.assertNotIn("LOW", body)
        self.assertIn("may take a moment to publish", body)
        self.assertIn("Advisory only", body)

    def test_posts_and_patches_only_after_rechecking_current_heads(self):
        report = {
            "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 99,
                     "analyzedAt": "2026-04-04T12:00:00Z",
                     "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
            "summary": "Do not copy this agent-authored text to a comment.",
            "riskAssessment": "LOW",
        }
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
                self.assertNotIn(report["summary"], data["body"])
            self.assertEqual(len(current_results), is_current.call_count)
            if expected == ["PATCH"]:
                self.assertTrue(writes[0][0].endswith("/issues/comments/7"))

    def test_older_retry_does_not_replace_newer_comment_for_same_pair(self):
        older = {
            "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 99,
                     "analyzedAt": "2026-04-04T11:00:00Z",
                     "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
            "summary": "Older report.",
            "riskAssessment": "LOW",
        }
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
