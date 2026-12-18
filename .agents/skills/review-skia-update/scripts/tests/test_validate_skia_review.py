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
    def validate(self, old_branch, new_branch, repo="dotnet/skia", update=None):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "1.json"
            report = make_report(old_branch, new_branch)
            report["meta"]["repo"] = repo
            if update:
                update(report)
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

    def test_all_passing_review_needs_no_recommendations(self):
        def no_actions(report):
            report["recommendations"] = []

        result = self.validate("chrome/m159", "chrome/m160", update=no_actions)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_findings_require_some_follow_up(self):
        for section, finding in (
            ("generatedFiles", {"status": "FAIL", "generatorError": "Generator stopped."}),
            ("companionPr", {"status": "REVIEW_REQUIRED", "changed": [{
                "path": "cgmanifest.json", "summary": "Updates the pin.",
            }]}),
        ):
            def no_actions(report):
                report[section] = {**report[section], **finding, "recommendations": []}
                report["recommendations"] = []
                report["riskAssessment"] = "HIGH"

            with self.subTest(section=section):
                result = self.validate("chrome/m159", "chrome/m160", update=no_actions)
                self.assertEqual(1, result.returncode, result.stdout + result.stderr)
                self.assertIn(f"{section}.recommendations is empty", result.stdout)
                self.assertIn("Top-level recommendations array is empty", result.stdout)

    def test_accepts_upstream_pins_recorded_by_the_deps_audit(self):
        def bump(report):
            report["depsAudit"] = {**report["depsAudit"], "status": "REVIEW_REQUIRED", "added": [{
                "name": "libpng", "url": "https://example/libpng", "revision": "1" * 40,
                "upstreamRevision": "1" * 40, "matchesUpstream": True, "summary": "New pin."}],
                "changed": [{"name": "zlib", "oldUrl": "u", "oldRevision": "2" * 40, "newUrl": "u",
                             "newRevision": "3" * 40, "upstreamRevision": "3" * 40,
                             "summary": "Matches upstream."}]}
            report["riskAssessment"] = "MEDIUM"

        result = self.validate("chrome/m159", "chrome/m160", update=bump)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_reviewers_may_escalate_risk_for_companion_findings(self):
        def breaking(report):
            report["companionPr"] = {**report["companionPr"], "status": "REVIEW_REQUIRED", "removed": [{
                "path": "binding/SkiaSharp/SKFoo.cs", "diff": "-public class SKFoo {}",
                "summary": "Removes a public wrapper."}]}
            report["riskAssessment"] = "HIGH"

        result = self.validate("chrome/m159", "chrome/m160", update=breaking)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
