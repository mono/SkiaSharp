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
    def test_notification_keeps_one_summary_for_the_current_pair(self):
        report = {
            "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 99,
                     "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
            "summary": "All generated bindings match and the dependency pins stayed the same.",
            "riskAssessment": "LOW",
        }
        source = Path("artifact")
        url = f"?pr=1234&skia={'a' * 40}&skiasharp={'b' * 40}"
        bot = "github-actions[bot]"
        for current, comments, expected in (
            (False, [], []),
            (True, [{"id": 7, "user": {"login": "someone"}, "body": MARKER}], ["POST"]),
            (True, [{"id": 7, "user": {"login": bot}, "body": MARKER + " old"}], ["PATCH"]),
            (True, [{"id": 7, "user": {"login": bot}, "body": comment_body(report)}], []),
        ):
            calls = []

            def api(endpoint, *args, data=None):
                calls.append((endpoint, args, data))
                return [comments] if "--paginate" in args else {}

            with patch("skia_sync_review_comment.read_review", return_value=report), \
                    patch("skia_sync_review_comment.is_current", return_value=current), \
                    patch("skia_sync_review_comment.api", side_effect=api):
                post_comment(source)
            writes = [call for call in calls if "-X" in call[1]]
            self.assertEqual(expected, [call[1][1] for call in writes])
            for endpoint, _, data in writes:
                self.assertIn(url, data["body"])
                self.assertTrue(data["body"].startswith(MARKER))
                self.assertIn(report["summary"], data["body"])
                self.assertIn("LOW risk", data["body"])
                self.assertIn("available after data publication", data["body"])
            if expected == ["PATCH"]:
                self.assertTrue(writes[0][0].endswith("/issues/comments/7"))

    def test_summary_is_a_bounded_plain_text_excerpt(self):
        summary = (
            "@reviewers #123 </blockquote>\n![example](https://example.test/image)\n"
            + "A long explanation. " * 100
        )
        report = {
            "meta": {"skiaPrNumber": 1234, "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
            "riskAssessment": "MEDIUM",
            "summary": summary,
        }

        body = comment_body(report)

        excerpt = body.split("<blockquote>")[1].split("</blockquote>")[0]
        self.assertIn("&lt;/blockquote&gt;", excerpt)
        self.assertNotIn("@reviewers", excerpt)
        self.assertNotIn("#123", excerpt)
        self.assertNotIn("https://example.test", excerpt)
        self.assertTrue(excerpt.endswith("..."))
        self.assertLess(len(excerpt), len(summary))


if __name__ == "__main__":
    unittest.main()
