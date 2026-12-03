"""Regression tests using real Git histories, pins and report entry points.

Run: python3 -m unittest discover -s .agents/skills/security-audit/scripts/tests -v
"""
import copy
import importlib.util
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))


def load(name, filename):
    spec = importlib.util.spec_from_file_location(name, SCRIPTS / filename)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


resolver = load("resolver", "resolve-skia-cves.py")
markdown = load("markdown", "render-security-audit-md.py")
schedule = load("schedule", "query-milestone-schedule.py")
chrome = load("chrome", "query-chrome-releases.py")
from skia_cve_evidence import prepare_presentation, verified_fixed


class ChromeExtractionTests(unittest.TestCase):
    def test_extracts_lts_and_chromeos_disclosures_without_duplicates(self):
        text = (
            "[$7000][123456] High CVE-2026-10001: Use after free in Skia. "
            "Reported by Example on 2026-01-01\n"
            "500138014 High CVE-2026-99220: Uninitialized Use in GPU\n"
            "[$500] [1478971] Medium CVE-2024-25557 Physical Pages UAF in PowerVR GPU\n"
            "High Fixes\u00a0 CVE-2025-0932 Use After Free in GPU driver\n"
            "[N/A][502282040] High CVE-2026-13805: Use after free in GFX. "
            "Reported by Google on 2026-04-13\n"
        )
        entries = chrome.extract_structured_cves(text, "https://example.test", "144.0.0.0", 144)
        by_id = {entry["cve_id"]: entry for entry in entries}
        self.assertEqual(len(entries), 5)
        self.assertEqual(by_id["CVE-2026-99220"]["bug_id"], "500138014")
        self.assertEqual(by_id["CVE-2024-25557"]["bug_id"], "1478971")
        self.assertIsNone(by_id["CVE-2025-0932"]["bug_id"])
        self.assertTrue(chrome.is_relevant_component(by_id["CVE-2026-13805"]["description"]))

    def test_descriptions_drop_date_trailer_and_restore_missing_in(self):
        cases = {
            "Out of bounds write in WebGL\u00a0 on\u00a0 2026-08-20": "Out of bounds write in WebGL",
            "Heap buffer overflow  GPU": "Heap buffer overflow in GPU",
            "Use after free\u00a0 GPU": "Use after free in GPU",
            "Out of bounds write in GPU on Mac": "Out of bounds write in GPU on Mac",
        }
        for raw, expected in cases.items():
            self.assertEqual(chrome.clean_description(raw), expected)


class BugTrailerMatchingTests(unittest.TestCase):
    def test_only_trailers_and_tracker_urls_yield_bug_ids(self):
        body = (
            "Roll skcms from 10736f2da359 to 4410736abc (3 revisions)\n\n"
            "Fixes overflow seen in 10736 frames; see crbug.com/10736x.\n"
            "https://issues.chromium.org/issues/4410736abc\n\n"
            "Bug: chromium:10736, b/20001\n"
            "Fixed: 30002\n"
            "Change-Id: I10736f2da359\n"
            "See https://issues.chromium.org/issues/40003\n"
        )
        self.assertEqual(resolver.bug_ids_in_message(body), {"10736", "20001", "30002", "40003"})
        self.assertEqual(resolver.bug_ids_in_message("Roll skcms 10736f2da359\n\nRefs 10736"), set())


class SupportScheduleTests(unittest.TestCase):
    def test_stable_lines_google_no_longer_patches_warn(self):
        support = {"stable": ["4.155", "4.156", "4.157", "4.158", "4.159"], "preview": ["4.160"]}
        alerts, status = schedule.build_support_alerts(
            support, {"Extended": 156, "Stable": 159, "Beta": 160}
        )
        self.assertEqual(status, "warn")
        flagged = sorted(a["message"].split()[2].rstrip(",") for a in alerts if "no longer patches" in a["message"])
        self.assertEqual(flagged, ["m155", "m157"])

        support["stable"] = ["4.156", "4.158", "4.159"]
        _, status = schedule.build_support_alerts(
            support, {"Extended": 156, "Stable": 159, "Beta": 160}
        )
        self.assertEqual(status, "ok")

    def test_newest_stable_line_behind_extended_stable_still_causes_drift(self):
        support = {"stable": ["4.154", "4.155"], "preview": ["4.160"]}
        _, status = schedule.build_support_alerts(
            support, {"Extended": 156, "Stable": 159, "Beta": 160}
        )
        self.assertEqual(status, "drift")


class ResolutionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.root = Path(cls.temp.name)
        cls.skia = cls.root / "skia"
        cls.repo = cls.root / "parent"
        for repo in (cls.skia, cls.repo):
            repo.mkdir()
            resolver.git(repo, "init", "--quiet")
            resolver.git(repo, "config", "user.name", "CVE regression fixture")
            resolver.git(repo, "config", "user.email", "fixture@example.invalid")
            resolver.git(repo, "config", "commit.gpgsign", "false")
        header = cls.skia / "include/core/SkMilestone.h"
        header.parent.mkdir(parents=True)
        header.write_text("#define SK_MILESTONE 155\n")
        resolver.git(cls.skia, "add", ".")
        resolver.git(cls.skia, "commit", "--quiet", "-m", "Original historical fix")
        cls.base = resolver.git(cls.skia, "rev-parse", "HEAD")
        header.write_text("#define SK_MILESTONE 159\n")
        resolver.git(cls.skia, "commit", "--quiet", "-am", "Bounds fix\n\nBug: chromium:123")
        cls.fix = resolver.git(cls.skia, "rev-parse", "HEAD")
        (cls.skia / "followup").write_text("Complete the bounds fix\n")
        resolver.git(cls.skia, "add", ".")
        resolver.git(cls.skia, "commit", "--quiet", "-m", "Follow-up\n\nBug: b/123")
        cls.followup = resolver.git(cls.skia, "rev-parse", "HEAD")
        (cls.skia / "unrelated").write_text("Different bug\n")
        resolver.git(cls.skia, "add", ".")
        resolver.git(cls.skia, "commit", "--quiet", "-m", "Unrelated\n\nBug: 1234")
        cls.tip = resolver.git(cls.skia, "rev-parse", "HEAD")
        (cls.repo / "scripts/infra/docs").mkdir(parents=True)
        (cls.repo / "scripts/infra/docs/versions.json").write_text(json.dumps({
            "support": {"stable": ["4.155", "4.156"], "preview": ["4.159"]}
        }))
        (cls.repo / "scripts/VERSIONS.txt").write_text("SkiaSharp nuget 4.159.0\n")
        resolver.git(cls.repo, "add", ".")
        resolver.git(cls.repo, "update-index", "--add", "--cacheinfo", f"160000,{cls.base},externals/skia")
        resolver.git(cls.repo, "commit", "--quiet", "-m", "Release pin")
        cls.release_parent = resolver.git(cls.repo, "rev-parse", "HEAD")
        resolver.git(cls.repo, "update-ref", "refs/remotes/origin/release/4.155.x", cls.release_parent)
        resolver.git(cls.repo, "update-index", "--cacheinfo", f"160000,{cls.tip},externals/skia")
        resolver.git(cls.repo, "commit", "--quiet", "-m", "Main pin")
        resolver.git(cls.repo, "update-ref", "refs/remotes/origin/main", "HEAD")
        cls.lines = [("main", "origin/main"), ("release/4.155.x", "origin/release/4.155.x")]

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def report(self):
        return {
            "meta": {"date": "2026-12-02", "schemaVersion": "1.0", "skiaMilestone": 159,
                     "skiaSubmoduleCommit": self.tip},
            "summary": {"needsAttention": 1, "undiscovered": 0, "falsePositive": 0,
                        "clean": 0, "totalCves": 1, "highestSeverity": "CRITICAL"},
            "versionVerification": [],
            "findings": [{"dependency": "skia", "status": "needs_attention", "cves": [{
                "id": "CVE-2016-0001", "severity": "CRITICAL", "cvss": 9.8,
                "description": "Historical overflow fixture", "source": "NVD",
                "assessment": "needs_review", "bugId": "123", "fixMilestone": "m121",
            }]}],
            "nextSteps": [],
        }

    def review(self, *commits):
        return {"CVE-2016-0001": {"commits": list(commits),
                                 "evidence": "Fixture advisory and complete patch reviewed."}}

    def resolve(self, reviewed=None, lines=None):
        return resolver.resolve(self.report(), self.repo, self.skia,
                                lines or self.lines, [], reviewed or {})

    def validate(self, report):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "report.json"
            path.write_text(json.dumps(report))
            return subprocess.run(
                [sys.executable, str(SCRIPTS / "validate-security-audit.py"), str(path)],
                text=True, capture_output=True,
            )

    def test_nested_nvd_and_blog_hints_preserve_all_bug_ids_and_versions(self):
        record = {"configurations": [{"nodes": [{"children": [{"cpeMatch": [{
            "criteria": "cpe:2.3:a:google:chrome:*:*:*:*:*:*:*:*",
            "versionEndExcluding": "121.0.1.2",
        }]}]}]}], "references": [
            {"url": "https://issues.chromium.org/issues/123?x=1"},
            {"url": "https://bugs.chromium.org/p/chromium/issues/detail?id=456"},
            {"url": "http://code.google.com/p/chromium/issues/detail?id=321"},
        ]}
        bugs, milestones, versions = resolver.hints({}, [
            record, {"bug_id": "789", "chrome_version": "122.0.1.3", "milestone": 122}
        ])
        self.assertEqual(bugs, ["123", "321", "456", "789"])
        self.assertEqual(milestones, [121, 122])
        self.assertEqual(versions, ["121.0.1.2", "122.0.1.3"])

    def test_chrome_entries_required_when_skia_component_or_bug_in_skia_history(self):
        chrome = [
            {"cve_id": "CVE-2026-0002", "component": "ANGLE", "bug_id": "999"},
            {"cve_id": "CVE-2026-0003", "component": "WebGL", "bug_id": "1234"},
            {"cve_id": "CVE-2026-0004", "component": "Skia", "bug_id": "888"},
        ]
        with self.assertRaisesRegex(ValueError, "CVE-2026-0003, CVE-2026-0004$"):
            resolver.resolve(self.report(), self.repo, self.skia, self.lines, chrome, {})

    def test_old_milestone_and_candidate_ancestry_never_close_without_review(self):
        result = self.resolve()
        cve = result["findings"][0]["cves"][0]
        self.assertEqual(cve["assessment"], "needs_review")
        self.assertEqual({c["commit"] for c in cve["candidateFixes"]}, {self.fix, self.followup})
        self.assertTrue(all(line["assessment"] == "needs_review" for line in cve["lines"]))
        self.assertEqual(result["summary"]["highestSeverity"], "CRITICAL")
        self.assertEqual(self.validate(result).returncode, 0)

    def test_multipart_fix_on_main_does_not_close_unfixed_release(self):
        result = self.resolve(self.review(self.base, self.fix, self.followup))
        cve = result["findings"][0]["cves"][0]
        main, release = cve["lines"]
        self.assertEqual(main["assessment"], "already_fixed")
        self.assertEqual([a["isAncestor"] for a in main["fixAncestry"]], [True, True, True])
        self.assertEqual(release["skiaCommit"], self.base)
        self.assertEqual(release["milestone"], 155)
        self.assertEqual([a["isAncestor"] for a in release["fixAncestry"]], [True, False, False])
        self.assertEqual(cve["assessment"], "needs_review")
        self.assertEqual(result["summary"]["highestSeverity"], "CRITICAL")
        self.assertEqual(self.validate(result).returncode, 0)

    def test_reviewed_cherry_pick_closes_line_but_unreviewed_pick_does_not(self):
        resolver.git(self.skia, "checkout", "--quiet", "-b", "pick-line", self.base)
        (self.skia / "picked").write_text("Bounds fix, cherry-picked\n")
        resolver.git(self.skia, "add", ".")
        resolver.git(self.skia, "commit", "--quiet", "-m", f"[M155] Bounds fix\n\nBug: 123\n(cherry picked from commit {self.fix})")
        pick = resolver.git(self.skia, "rev-parse", "HEAD")
        resolver.git(self.skia, "checkout", "--quiet", "--detach", self.tip)
        resolver.git(self.repo, "update-index", "--cacheinfo", f"160000,{pick},externals/skia")
        tree = resolver.git(self.repo, "write-tree")
        parent = resolver.git(self.repo, "commit-tree", tree, "-p", self.release_parent, "-m", "Picked pin")
        resolver.git(self.repo, "update-ref", "refs/remotes/origin/release/4.156.x", parent)
        lines = [("main", "origin/main"), ("release/4.156.x", "origin/release/4.156.x")]
        review = self.review(self.fix)
        self.assertEqual(self.resolve(review, lines)["findings"][0]["cves"][0]["assessment"], "needs_review")
        review["CVE-2016-0001"]["cherryPicks"] = {self.fix: [pick]}
        result = self.resolve(review, lines)
        cve = result["findings"][0]["cves"][0]
        self.assertEqual(cve["assessment"], "already_fixed")
        self.assertEqual(cve["lines"][1]["fixAncestry"][0]["cherryPick"], pick)
        self.assertEqual(self.validate(result).returncode, 0)
        cve["fixVerification"]["cherryPicks"] = {}
        self.assertFalse(verified_fixed(cve))

    def test_fixed_chrome_build_closes_only_lines_with_equivalent_fixes(self):
        records = [{"id": "CVE-2016-0001", "chrome_version": "121.0.1.2"}]
        lookup = lambda versions: {v: self.tip for v in versions}
        result = resolver.resolve(self.report(), self.repo, self.skia, self.lines, records, {},
                                  build_lookup=lookup)
        cve = result["findings"][0]["cves"][0]
        self.assertEqual(cve["fixVerification"]["method"], "chrome_build")
        self.assertEqual(set(cve["fixVerification"]["commits"]), {self.fix, self.followup})
        self.assertEqual([l["assessment"] for l in cve["lines"]], ["already_fixed", "needs_review"])
        self.assertEqual(cve["assessment"], "needs_review")
        self.assertEqual(self.validate(result).returncode, 0)
        # A plain cherry-pick (no trailer) of both fixes is matched by stable patch-id.
        resolver.git(self.skia, "checkout", "--quiet", "--detach", self.base)
        resolver.git(self.skia, "cherry-pick", self.fix, self.followup)
        pick = resolver.git(self.skia, "rev-parse", "HEAD")
        resolver.git(self.skia, "checkout", "--quiet", "--detach", self.tip)
        resolver.git(self.repo, "update-index", "--cacheinfo", f"160000,{pick},externals/skia")
        tree = resolver.git(self.repo, "write-tree")
        parent = resolver.git(self.repo, "commit-tree", tree, "-p", self.release_parent, "-m", "Auto pin")
        resolver.git(self.repo, "update-ref", "refs/remotes/origin/release/4.157.x", parent)
        lines = [("main", "origin/main"), ("release/4.157.x", "origin/release/4.157.x")]
        result = resolver.resolve(self.report(), self.repo, self.skia, lines, records, {},
                                  build_lookup=lookup)
        cve = result["findings"][0]["cves"][0]
        self.assertEqual(cve["assessment"], "already_fixed")
        self.assertTrue(all(a.get("cherryPickIsAncestor") for a in cve["lines"][1]["fixAncestry"]))
        self.assertEqual(self.validate(result).returncode, 0)

    def test_verified_history_is_retained_but_not_headline_severity(self):
        result = self.resolve(self.review(self.base))
        cve = result["findings"][0]["cves"][0]
        self.assertTrue(verified_fixed(cve))
        self.assertEqual(result["summary"]["totalCves"], 1)
        self.assertEqual(result["summary"]["highestSeverity"], "NONE")
        self.assertEqual(self.validate(result).returncode, 0)
        text = markdown.render_md(result)
        self.assertIn("Verified fixed (historical): 1", text)
        self.assertNotIn("| CRITICAL", text)
        self.assertIn(self.base, text)
        prepared = prepare_presentation(copy.deepcopy(result))
        self.assertTrue(prepared["findings"][0]["cves"][0]["_verifiedFixed"])
        prepared["cgAlerts"] = {"alerts": [{"severity": "High"}]}
        self.assertEqual(prepare_presentation(prepared)["summary"]["highestSeverity"], "HIGH")

    def test_closed_third_party_disclosures_are_not_counted_as_unresolved(self):
        result = self.resolve(self.review(self.base))
        result["findings"].append({
            "dependency": "libpng", "status": "needs_attention",
            "cves": [
                {"id": "CVE-2026-0001", "severity": "CRITICAL", "description": "Fixed",
                 "source": "Advisory", "assessment": "already_fixed", "evidence": "Fix is present."},
                {"id": "CVE-2026-0002", "severity": "HIGH", "description": "Unreviewed",
                 "source": "Advisory", "assessment": "needs_review"},
            ],
        })
        prepared = prepare_presentation(copy.deepcopy(result))
        fixed, unresolved = prepared["findings"][1]["cves"]
        self.assertTrue(fixed["_closed"])
        self.assertFalse(unresolved["_closed"])
        self.assertEqual(prepared["summary"]["highestSeverity"], "HIGH")
        self.assertEqual(prepared["summary"]["openBySeverity"]["CRITICAL"], 0)
        self.assertEqual(prepared["summary"]["openBySeverity"]["HIGH"], 1)
        self.assertEqual(prepared["summary"]["closedCves"], 2)
        vendor = markdown.render_md(result).split("libpng — Needs attention", 1)[1]
        self.assertIn("| Unresolved / affected CVEs | 1 |", vendor)
        self.assertIn("Closed disclosures: 1", vendor)
        self.assertIn("CVE-2026-0001 | already_fixed | Fix is present.", vendor)
        self.assertNotIn("🔴 CRITICAL", vendor)

    def test_missing_stable_line_stays_unresolved_and_preview_uses_matching_main(self):
        lines = resolver.discover_lines(self.repo, "origin")
        self.assertIn(("release/4.156.x", "origin/release/4.156.x"), lines)
        self.assertIn(("release/4.159.x", "origin/main"), lines)
        result = self.resolve(self.review(self.base), lines)
        cve = result["findings"][0]["cves"][0]
        missing = next(line for line in cve["lines"] if line["branch"] == "release/4.156.x")
        self.assertIn("could not be verified", missing["note"])
        self.assertEqual(cve["assessment"], "needs_review")
        self.assertEqual(result["summary"]["highestSeverity"], "CRITICAL")
        self.assertEqual(self.validate(result).returncode, 0)

    def test_validator_rejects_unsupported_closure_even_in_clean_vendor_findings(self):
        for assessment in ("already_fixed", "false_positive", "nvd_range_error"):
            for key in ("cves", "nonChromeCves"):
                with self.subTest(assessment=assessment, key=key):
                    result = self.resolve(self.review(self.base))
                    finding = result["findings"][0]
                    cve = finding["cves"][0]
                    cve["assessment"] = assessment
                    del cve["fixVerification"]
                    if key == "nonChromeCves":
                        finding[key] = finding.pop("cves")
                    validation = self.validate(result)
                    self.assertEqual(validation.returncode, 1)
                    self.assertIn("positive ancestry", validation.stdout)
        result = self.resolve(self.review(self.base))
        result["findings"][0]["cves"][0]["lines"][0]["skiaCommit"] = self.fix
        self.assertIn("does not match the assessed pin", self.validate(result).stdout)
        prepared = prepare_presentation(result)
        self.assertFalse(prepared["findings"][0]["cves"][0]["_verifiedFixed"])
        self.assertEqual(prepared["summary"]["highestSeverity"], "CRITICAL")

    def test_cli_rejects_incomplete_nvd_and_missing_disclosures(self):
        with tempfile.TemporaryDirectory() as directory:
            directory = Path(directory)
            report_path = directory / "report.json"
            nvd_path = directory / "nvd.json"
            output_path = directory / "resolved.json"
            report_path.write_text(json.dumps(self.report()))
            command = [sys.executable, str(SCRIPTS / "resolve-skia-cves.py"), str(report_path),
                       "--repo", str(self.repo), "--skia", str(self.skia),
                       "--line", "main=origin/main", "--nvd", str(nvd_path),
                       "--output", str(output_path)]
            nvd_path.write_text(json.dumps({"totalResults": 2, "startIndex": 0,
                                           "vulnerabilities": [{"cve": {"id": "CVE-2016-0001"}}]}))
            result = subprocess.run(command, text=True, capture_output=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Incomplete NVD pagination", result.stderr)
            nvd_path.write_text(json.dumps({"totalResults": 1, "startIndex": 0,
                                           "vulnerabilities": [{"cve": {"id": "CVE-2016-0002"}}]}))
            result = subprocess.run(command, text=True, capture_output=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Source CVEs missing", result.stderr)
            self.assertFalse(output_path.exists())
            nvd_path.write_text(json.dumps({"totalResults": 1, "startIndex": 0,
                                           "vulnerabilities": [{"cve": {"id": "CVE-2016-0001"}}]}))
            subprocess.run(command, check=True, text=True, capture_output=True)
            for script in ("render-security-audit.py", "render-security-audit-md.py"):
                subprocess.run([sys.executable, str(SCRIPTS / script), str(output_path)],
                               check=True, text=True, capture_output=True)
            self.assertIn("Per-line exposure", output_path.with_suffix(".md").read_text())
            html = output_path.with_suffix(".html").read_text()
            self.assertIn('"assessment": "needs_review"', html)
            self.assertIn("Per-line exposure", html)

    def test_parent_checkout_cannot_masquerade_as_uninitialized_skia(self):
        with self.assertRaisesRegex(ValueError, "initialized Skia repository"):
            nested = self.repo / "externals/skia"
            nested.mkdir(parents=True, exist_ok=True)
            resolver.resolve(self.report(), self.repo, nested, self.lines, [], {})


if __name__ == "__main__":
    unittest.main()
