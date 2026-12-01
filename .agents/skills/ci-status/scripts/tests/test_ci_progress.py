"""Focused tests for ci-progress.py target parsing, state counting and run association."""

import importlib.util
import unittest
from pathlib import Path
from unittest import mock

SCRIPT = Path(__file__).resolve().parents[1] / "ci-progress.py"
spec = importlib.util.spec_from_file_location("ci_progress", SCRIPT)
cp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cp)


class ParseTargetTests(unittest.TestCase):
    def test_disambiguates_target_kinds(self):
        self.assertEqual(cp.parse_target("5909"), {"kind": "pr", "value": 5909})
        self.assertEqual(cp.parse_target("#5909")["kind"], "pr")
        self.assertEqual(cp.parse_target("build:3150117")["value"], 3150117)
        url = "https://dev.azure.com/dnceng-public/public/_build/results?buildId=1704056&view=results"
        self.assertEqual(cp.parse_target(url), {"kind": "build", "value": 1704056, "org": "dnceng-public"})
        self.assertEqual(cp.parse_target("449c197d4bf2")["kind"], "commit")
        self.assertEqual(cp.parse_target("release/4.123.x"), {"kind": "branch", "value": "release/4.123.x"})
        self.assertEqual(cp.parse_target("origin/main")["value"], "main")
        # An all-hex branch name needs the explicit prefix.
        self.assertEqual(cp.parse_target("branch:cafe123"), {"kind": "branch", "value": "cafe123"})


class TimelineTests(unittest.TestCase):
    def test_non_success_states_are_not_counted_as_success(self):
        recs = [
            {"id": "s1", "type": "Stage", "name": "Build", "order": 1, "state": "completed", "result": "succeeded"},
            {"id": "p1", "type": "Phase", "parentId": "s1"},
            {"id": "j1", "type": "Job", "parentId": "p1", "name": "ok", "state": "completed", "result": "succeeded"},
            {"id": "j2", "type": "Job", "parentId": "p1", "name": "skip", "state": "completed", "result": "skipped"},
            {"id": "j3", "type": "Job", "parentId": "p1", "name": "cancel", "state": "completed", "result": "canceled"},
            {"id": "j4", "type": "Job", "parentId": "p1", "name": "odd", "state": "completed", "result": "weird"},
            {"id": "j5", "type": "Job", "parentId": "p1", "name": "run", "state": "inProgress", "result": None},
            {"id": "t1", "type": "Task", "parentId": "j5", "state": "completed", "result": "succeeded"},
            {"id": "t2", "type": "Task", "parentId": "j5", "state": "pending", "result": None},
            {"id": "t3", "type": "Task", "parentId": "j3", "state": "completed", "result": "failed",
             "issues": [{"type": "error", "message": "boom"}, {"type": "warning", "message": "meh"}]},
            {"id": "s2", "type": "Stage", "name": "Sign", "order": 2, "state": "pending", "result": None},
        ]
        p = cp.summarize_timeline(recs)
        jobs = p["jobs"]
        self.assertEqual((jobs["success"], jobs["skipped"], jobs["canceled"], jobs["unknown"], jobs["running"]),
                         (1, 1, 1, 1, 1))
        # Unknown is not "done"; percent counts finished jobs only, not successes.
        self.assertEqual((jobs["done"], jobs["total"], jobs["percent"]), (3, 5, 60.0))
        self.assertEqual(p["unexpandedStages"], 1)
        run = next(j for j in p["stages"][0]["jobs"] if j["name"] == "run")
        self.assertEqual(run["tasks"], {"done": 1, "total": 2, "failed": 0})
        # Errors usually live on the failing task, so they surface on the job.
        self.assertEqual(next(j for j in p["stages"][0]["jobs"] if j["name"] == "cancel")["issues"], ["boom"])


class AssociationTests(unittest.TestCase):
    def test_public_pr_run_is_flagged_stale_when_head_moved(self):
        builds = [
            {"id": 2, "sourceBranch": "refs/pull/7/merge", "triggerInfo": {"pr.number": "8", "pr.sourceSha": "a" * 40}},
            {"id": 1, "sourceBranch": "refs/pull/7/merge", "triggerInfo": {"pr.number": "7", "pr.sourceSha": "b" * 40}},
        ]
        b, current, _ = cp.public_for_pr(builds, 7, "c" * 40)
        self.assertEqual((b["id"], current), (1, False))
        self.assertEqual(cp.public_for_pr(builds, 7, "b" * 40)[1], True)
        self.assertEqual(cp.public_for_pr(builds, 9, "b" * 40)[0], None)

    def test_tests_run_requires_exact_package_resource(self):
        package = {"id": 100, "sourceBranch": "refs/heads/x", "queueTime": "2026-01-01T00:00:00Z"}
        newer = {"id": 201, "queueTime": "2026-01-01T02:00:00Z"}
        exact = {"id": 200, "queueTime": "2026-01-01T01:00:00Z"}
        older = {"id": 199, "queueTime": "2025-12-31T00:00:00Z"}
        resources = {201: 101, 200: 100, 199: 100}
        with mock.patch.object(cp, "list_builds", side_effect=[[newer, exact, older], []]), \
             mock.patch.object(cp, "tests_resource_run", side_effect=resources.get) as res:
            found, _ = cp.find_tests_for_package(package, 10)
        self.assertEqual(found["id"], 200)
        self.assertNotIn(mock.call(199), res.call_args_list)
        with mock.patch.object(cp, "list_builds", side_effect=[[newer], []]), \
             mock.patch.object(cp, "tests_resource_run", side_effect=resources.get):
            self.assertIsNone(cp.find_tests_for_package(package, 10)[0])

    def test_missing_tests_waits_only_while_package_unfinished(self):
        self.assertEqual(cp.tests_not_found({"state": "running", "number": "1.0"}, "none")["status"], "waiting")
        self.assertEqual(cp.tests_not_found({"state": "failed", "number": "1.0"}, "none")["status"], "missing")


if __name__ == "__main__":
    unittest.main()
