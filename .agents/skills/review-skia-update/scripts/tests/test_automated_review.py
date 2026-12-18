import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from automated_review import SECTIONS, annotate, finalize, report_path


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
