import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from automated_review import SECTIONS, annotate, finalize, report_path
from publish_review import MARKER, notify, persist, review_comment


class AutomatedReviewTests(unittest.TestCase):
    def test_same_report_is_staged_for_ci_and_embedded_locally(self):
        prose = {"summary": "The deterministic checks found no differences requiring review.",
                 "recommendations": ["Confirm the published heads before merging."]}
        shas = {key: character * 40 for key, character in zip(
            ("prHead", "base", "upstream", "companionHead", "companionBase", "oldUpstream", "generator"),
            "abcdef0",
        )}
        raw = {
            "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 4321, "upstreamBranch": "chrome/m160",
                     "oldUpstreamBranch": "chrome/m160", "analyzedAt": "2026-12-18T00:00:00Z", "shas": shas},
            **{section: {"status": "PASS", "unchanged": 0} for section in SECTIONS},
        }
        raw["generatedFiles"] = {"status": "PASS", "checked": ["binding/SkiaSharp/Generated"]}
        raw["companionPr"]["prNumber"] = 4321
        notes = {**prose, "riskAssessment": "LOW", **{section: prose for section in SECTIONS}}
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            evidence = root / "raw-results.json"
            annotations = root / "annotations.json"
            evidence.write_text(json.dumps(raw))
            annotations.write_text(json.dumps(notes))
            digest = hashlib.sha256(evidence.read_bytes()).hexdigest()
            (root / "evidence.sha256").write_text(digest)
            finalize(evidence, annotations, root / "artifact", digest)
            finalize(evidence, annotations, root / "local")
            pair = report_path(1234, shas["prHead"], shas["companionHead"])
            self.assertEqual((root / "artifact" / pair).read_bytes(), (root / "local" / pair).read_bytes())
            self.assertFalse((root / "artifact" / pair.with_suffix(".html")).exists())
            page = (root / "local" / pair.with_suffix(".html")).read_text()
            self.assertIn("const DATA = ", page)
            self.assertIn(shas["companionHead"], page)

    def test_annotations_cannot_replace_pinned_metadata_or_diff(self):
        prose = {"summary": "A review summary", "recommendations": ["Review the diff."]}
        raw = {
            "meta": {key: key for key in ("skiaPrNumber", "skiasharpPrNumber",
                                         "upstreamBranch", "oldUpstreamBranch", "analyzedAt", "shas")},
            **{section: {"status": "PASS"} for section in SECTIONS},
        }
        raw["companionPr"]["changed"] = [{"path": "binding/example.cs", "diff": "original diff"}]
        notes = {**prose, "riskAssessment": "LOW", "meta": {"shas": "changed"},
                 **{section: dict(prose) for section in SECTIONS}}
        notes["companionPr"]["changed"] = {
            "binding/example.cs": {"summary": "Explains the change", "diff": "replacement"},
        }
        review = annotate(raw, notes)
        self.assertEqual(raw["meta"]["shas"], review["meta"]["shas"])
        self.assertEqual("original diff", review["companionPr"]["changed"][0]["diff"])
        self.assertEqual("Explains the change", review["companionPr"]["changed"][0]["summary"])
        notes["companionPr"]["changed"] = {}
        with self.assertRaisesRegex(ValueError, "must match all evidence"):
            annotate(raw, notes)

    def test_late_pair_does_not_replace_current_report(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            publish = root / "aw-data"
            for name, skia, companion, current in (
                ("latest", "a" * 40, "b" * 40, True),
                ("late", "c" * 40, "d" * 40, False),
                ("duplicate", "a" * 40, "b" * 40, True),
            ):
                path = report_path(1234, skia, companion)
                source = root / name
                report = source / path
                report.parent.mkdir(parents=True)
                report.write_text(name)
                meta = {"skiaPrNumber": 1234, "skiasharpPrNumber": 99,
                        "shas": {"prHead": skia, "companionHead": companion}}
                with patch("publish_review.read_review", return_value=(report, {"meta": meta})), \
                        patch("publish_review.is_current", return_value=current):
                    persist(source, publish)
            latest = json.loads((publish / "1234/latest.json").read_text())
            self.assertEqual(report_path(1234, "a" * 40, "b" * 40).name, latest["report"])
            self.assertEqual("latest", (publish / "1234" / latest["report"]).read_text())
            self.assertTrue((publish / report_path(1234, "c" * 40, "d" * 40)).is_file())

    def test_notification_keeps_one_summary_for_the_current_pair(self):
        report = {
            "meta": {"skiaPrNumber": 1234, "skiasharpPrNumber": 99,
                     "shas": {"prHead": "a" * 40, "companionHead": "b" * 40}},
            "summary": "All generated bindings match and the dependency pins stayed the same.",
            "riskAssessment": "LOW",
        }
        incoming = {**report, "summary": "New annotations from a replay, not the published summary."}
        source = Path("artifact")
        dest = Path("aw-data")
        path = report_path(1234, "a" * 40, "b" * 40)
        url = f"?pr=1234&skia={'a' * 40}&skiasharp={'b' * 40}"
        bot = "github-actions[bot]"
        for current, comments, expected in (
            (False, [], []),
            (True, [{"id": 7, "user": {"login": "someone"}, "body": MARKER}], ["POST"]),
            (True, [{"id": 7, "user": {"login": bot}, "body": MARKER + " old"}], ["PATCH"]),
            (True, [{"id": 7, "user": {"login": bot}, "body": review_comment(report)}], []),
        ):
            calls = []

            def api(endpoint, *args, data=None):
                calls.append((endpoint, args, data))
                return [comments] if "--paginate" in args else {}

            with patch("publish_review.read_review", return_value=(source / path, incoming)), \
                    patch("publish_review.validated_report", return_value=report) as validate, \
                    patch("publish_review.is_current", return_value=current), \
                    patch("publish_review.api", side_effect=api):
                notify(source, dest)
            if current:
                validate.assert_called_once_with(dest / path)
            else:
                validate.assert_not_called()
            writes = [call for call in calls if "-X" in call[1]]
            self.assertEqual(expected, [call[1][1] for call in writes])
            for endpoint, _, data in writes:
                self.assertIn(url, data["body"])
                self.assertTrue(data["body"].startswith(MARKER))
                self.assertIn(report["summary"], data["body"])
                self.assertIn("LOW risk", data["body"])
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

        body = review_comment(report)

        excerpt = body.split("<blockquote>")[1].split("</blockquote>")[0]
        self.assertIn("&lt;/blockquote&gt;", excerpt)
        self.assertNotIn("@reviewers", excerpt)
        self.assertNotIn("#123", excerpt)
        self.assertNotIn("https://example.test", excerpt)
        self.assertTrue(excerpt.endswith("..."))
        self.assertLess(len(excerpt), len(summary))
