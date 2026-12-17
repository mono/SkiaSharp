import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


VALIDATOR = Path(__file__).resolve().parents[1] / "validate-skia-review.py"


def make_report(old_branch, new_branch):
    section = {"status": "PASS", "unchanged": 0, "summary": "No changes.", "recommendations": ["None."]}
    return {
        "meta": {
            "schemaVersion": "1.0",
            "skiaPrNumber": 1,
            "skiasharpPrNumber": 2,
            "repo": "dotnet/skia",
            "oldUpstreamBranch": old_branch,
            "upstreamBranch": new_branch,
            "analyzedAt": "2026-01-01T00:00:00Z",
            "shas": {"prHead": "a" * 40, "base": "b" * 40, "upstream": "c" * 40},
        },
        "summary": "A valid review summary that is long enough to describe the update.",
        "recommendations": ["Review the update."],
        "generatedFiles": {
            "status": "PASS",
            "checked": ["binding/SkiaSharp/Generated"],
            "summary": "No mismatches.",
            "recommendations": ["None."],
        },
        "upstreamIntegrity": section,
        "interopIntegrity": section,
        "depsAudit": section,
        "riskAssessment": "LOW",
        "companionPr": {
            **section,
            "prNumber": 2,
        },
    }


class ValidateSkiaReviewTests(unittest.TestCase):
    def validate(self, old_branch, new_branch, repo="dotnet/skia"):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "1.json"
            report = make_report(old_branch, new_branch)
            report["meta"]["repo"] = repo
            path.write_text(json.dumps(report), encoding="utf-8")
            return subprocess.run(
                [sys.executable, str(VALIDATOR), str(path)],
                capture_output=True,
                text=True,
            )

    def test_accepts_main_and_milestone_upstream_branches(self):
        for old_branch, new_branch in (
            ("chrome/m159", "chrome/m160"),
            ("chrome/m159", "main"),
            ("main", "main"),
            ("main", "chrome/m160"),
        ):
            with self.subTest(old_branch=old_branch, new_branch=new_branch):
                result = self.validate(old_branch, new_branch)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_rejects_invalid_upstream_branches(self):
        for old_branch, new_branch, field in (
            ("chrome/m159", "main-extra", "upstreamBranch"),
            ("chrome/m", "main", "oldUpstreamBranch"),
        ):
            with self.subTest(old_branch=old_branch, new_branch=new_branch):
                result = self.validate(old_branch, new_branch)
                self.assertEqual(1, result.returncode, result.stdout + result.stderr)
                self.assertIn(f"Schema: meta.{field}", result.stdout)

    def test_accepts_cached_pre_transfer_reviews(self):
        result = self.validate("chrome/m159", "chrome/m160", repo="mono/skia")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
