import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import call, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import land_sync as landing
import publish_review as publisher
from sync_messages import (BOT_ID, COMMENT_MARKER, DATA_KEY, SHARP, SKIA, pair, path_for, persist, stamp,
                           timestamp)

NATIVE = "a" * 40
PARENT = "b" * 40
MERGE = "c" * 40
REPIN = "d" * 40
LANDED = "e" * 40
BASE = "f" * 40
REVISIONS = pair(21, 43, NATIVE, PARENT)
DRAFTS = {"skia": {"subject": "Sync Skia m160", "body": "Bring in upstream fixes."},
          "skiasharp": {"subject": "Update SkiaSharp to Skia m160", "body": "Pin the updated native tree."}}
PUBLISHED_AT = "2026-12-19T00:00:00Z"
APPROVAL = timestamp("2026-12-19T00:01:00Z")


def pull(repo, pr_number, head, *, merged=None):
    companion_repo, companion_pr = (SKIA, 21) if repo == SHARP else (SHARP, 43)
    return {
        "number": pr_number, "html_url": f"https://github.com/{repo}/pull/{pr_number}",
        "body": f"Requires https://github.com/{companion_repo}/pull/{companion_pr}",
        "head": {"ref": "skia-sync/m160", "sha": head, "repo": {"full_name": repo}},
        "base": {"ref": "main" if repo == SHARP else "skiasharp", "sha": BASE, "repo": {"full_name": repo}},
        "state": "closed" if merged else "open", "merged": merged is not None, "draft": False,
        "merge_commit_sha": merged,
    }


class MessagePublicationTests(unittest.TestCase):
    def test_exact_pair_messages_are_immutable(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            path = root / "source" / path_for(REVISIONS)
            path.parent.mkdir(parents=True)
            path.write_text(json.dumps({**REVISIONS, **DRAFTS}))
            dest = root / DATA_KEY
            persist(root / "source", dest)
            stored = dest / path_for(REVISIONS)
            first = stored.read_text()
            alternative = {**DRAFTS, "skia": {"subject": "Another subject", "body": "Another body."}}
            path.write_text(json.dumps({**REVISIONS, **alternative}))
            persist(root / "source", dest)
            self.assertEqual(stored.read_text(), first)
            path.write_text(json.dumps({**REVISIONS, **DRAFTS, "skiasharp_head": REPIN}))
            with self.assertRaisesRegex(ValueError, "filename mismatch"):
                persist(root / "source", dest)

    def test_messages_can_publish_before_the_advisory_review(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            path = root / DATA_KEY / path_for(REVISIONS)
            path.parent.mkdir(parents=True)
            path.write_text(json.dumps({**REVISIONS, **DRAFTS, "published_at": PUBLISHED_AT}))
            with patch.object(publisher, "is_current", return_value=True), \
                    patch.object(publisher, "api", return_value=[[]]) as api:
                publisher.notify(REVISIONS, root)
                body = api.call_args.kwargs["data"]["body"]
            self.assertIn("Review summary for this revision pair has not been published", body)
            self.assertIn(stamp(REVISIONS, DRAFTS, PUBLISHED_AT), body)
            self.assertIn(DRAFTS["skiasharp"]["subject"], body)
            report = root / "skia-sync" / path_for(REVISIONS)
            report.parent.mkdir(parents=True)
            report.touch()
            comment = {"id": 17, "user": {"id": BOT_ID}, "body": body}
            with patch.object(publisher, "is_current", return_value=True), \
                    patch.object(publisher, "api", return_value=[[comment]]) as api:
                publisher.notify(REVISIONS, root)
                self.assertEqual(api.call_args.args[1:], ("-X", "PATCH"))
                updated = api.call_args.kwargs["data"]["body"]
            self.assertIn("Review summary for this revision pair](https://", updated)
            self.assertIn(stamp(REVISIONS, DRAFTS, PUBLISHED_AT), updated)

    def test_pair_that_changes_during_comment_read_is_not_published(self):
        with tempfile.TemporaryDirectory() as temp, \
                patch.object(publisher, "is_current", side_effect=[True, False]), \
                patch.object(publisher, "api", return_value=[[]]) as api:
            publisher.notify(REVISIONS, Path(temp))
            self.assertEqual(api.call_count, 1)


class LandingTests(unittest.TestCase):
    def test_requires_trusted_comment_and_messages_published_before_approval(self):
        record = {**REVISIONS, **DRAFTS, "published_at": PUBLISHED_AT}
        body = f"{COMMENT_MARKER}\n{stamp(REVISIONS, DRAFTS, PUBLISHED_AT)}"
        data_ref = {"object": {"sha": BASE}}
        with patch.object(landing, "contents", return_value=json.dumps(record)), \
                patch.object(landing, "api", side_effect=[data_ref, [[{"user": {"id": 4}, "body": body}]]]):
            with self.assertRaisesRegex(ValueError, "trusted Skia sync comment"):
                landing.published_messages(REVISIONS, APPROVAL)
        with patch.object(landing, "contents", return_value=json.dumps(record)), \
                patch.object(landing, "api", return_value=data_ref):
            with self.assertRaisesRegex(ValueError, "after this approval"):
                landing.published_messages(REVISIONS, timestamp("2026-12-18T23:59:00Z"))
        with patch.object(landing, "contents", return_value=json.dumps(record)), \
                patch.object(landing, "api", side_effect=[data_ref, [[{"user": {"id": BOT_ID}, "body": body}]]]):
            self.assertEqual(landing.published_messages(REVISIONS, APPROVAL), (DRAFTS, BASE))

    def test_missing_messages_stop_before_any_landing_side_effect(self):
        native, parent = pull(SKIA, 21, NATIVE), pull(SHARP, 43, PARENT)
        with patch.object(landing, "pr", side_effect=[parent, native]), \
                patch.object(landing, "pin", return_value=(NATIVE,)), \
                patch.object(landing, "published_messages", side_effect=ValueError("No merge messages")), \
                patch.object(landing, "release_branches") as release, \
                patch.object(landing, "merge") as merge:
            with self.assertRaisesRegex(ValueError, "No merge messages"):
                landing.land(43, APPROVAL)
            release.assert_not_called()
            merge.assert_not_called()

    def test_lands_with_both_messages_without_review_report(self):
        native, parent = pull(SKIA, 21, NATIVE), pull(SHARP, 43, PARENT)
        native_done = pull(SKIA, 21, NATIVE, merged=MERGE)
        repinned = pull(SHARP, 43, REPIN)
        parent_done = pull(SHARP, 43, REPIN, merged=LANDED)
        order = []
        with patch.object(landing, "pr", side_effect=[parent, native, native_done, repinned, parent_done]), \
                patch.object(landing, "pin", side_effect=[(NATIVE,), (MERGE,)]), \
                patch.object(landing, "published_messages", return_value=(DRAFTS, BASE)) as drafts, \
                patch.object(landing, "checks"), patch.object(landing, "unchanged"), \
                patch.object(landing, "api", return_value={"merge_base_commit": {"sha": BASE}}), \
                patch.object(landing, "release_branches", side_effect=lambda *a, **k: order.append("preserve")), \
                patch.object(landing, "merge", side_effect=lambda repo, *a: order.append(repo) or
                             (MERGE if repo == SKIA else LANDED)) as merge, \
                patch.object(landing, "native_merge", return_value=(MERGE, BASE)), \
                patch.object(landing, "repin", side_effect=lambda *a: order.append("repin") or REPIN), \
                patch.object(landing, "verify_repin"), patch.object(landing, "verify_ci") as ci, \
                patch.object(landing, "summary"):
            landing.land(43, APPROVAL)
            self.assertEqual(order, ["preserve", SKIA, "repin", SHARP])
            self.assertEqual([item.args[:4] for item in merge.call_args_list], [
                (SKIA, native, DRAFTS["skia"], "merge"), (SHARP, repinned, DRAFTS["skiasharp"], "squash"),
            ])
            drafts.assert_called_once_with(REVISIONS, APPROVAL)
            ci.assert_called_once_with(LANDED)

    def test_resumes_using_original_pair_without_repinning_again(self):
        native = pull(SKIA, 21, NATIVE, merged=MERGE)
        parent = pull(SHARP, 43, REPIN)
        with patch.object(landing, "pr", side_effect=[parent, native, pull(SHARP, 43, REPIN, merged=LANDED)]), \
                patch.object(landing, "pin", return_value=(MERGE,)), \
                patch.object(landing, "published_messages", return_value=(DRAFTS, BASE)) as drafts, \
                patch.object(landing, "checks"), patch.object(landing, "unchanged"), \
                patch.object(landing, "release_branches") as release, \
                patch.object(landing, "merge", return_value=LANDED) as merge, \
                patch.object(landing, "native_merge", return_value=(MERGE, BASE)), \
                patch.object(landing, "commit", return_value={"parents": [{"sha": PARENT}]}), \
                patch.object(landing, "repin") as repin, patch.object(landing, "verify_repin") as verify, \
                patch.object(landing, "verify_ci"), patch.object(landing, "summary"):
            landing.land(43, APPROVAL)
            verify.assert_called_once_with(REPIN, PARENT, NATIVE, MERGE)
            drafts.assert_called_once_with(REVISIONS, APPROVAL)
            repin.assert_not_called()
            release.assert_called_once_with(native, parent, BASE, resume=True)
            self.assertEqual(merge.call_args.args[:4], (SHARP, parent, DRAFTS["skiasharp"], "squash"))

    def test_native_merge_rejects_a_different_tree(self):
        with patch.object(landing, "commit", side_effect=[
                {"parents": [{"sha": BASE}, {"sha": NATIVE}], "tree": {"sha": BASE}},
                {"tree": {"sha": MERGE}},
        ]):
            with self.assertRaisesRegex(ValueError, "preserve the proposed head tree"):
                landing.native_merge(pull(SKIA, 21, NATIVE, merged=MERGE), NATIVE)

    def test_live_pr_checks_stop_if_the_head_moves(self):
        parent = pull(SHARP, 43, PARENT)
        result = subprocess.CompletedProcess([], 0, stdout='[{"name":"build","bucket":"pass"}]')
        with patch.object(landing.subprocess, "run", return_value=result), \
                patch.object(landing, "pr", return_value=pull(SHARP, 43, REPIN)):
            with self.assertRaisesRegex(ValueError, "changed during landing"):
                landing.checks(SHARP, parent)

    def test_comment_authorization_checks_the_rerun_actor(self):
        env = {
            "GITHUB_WORKFLOW_REF": f"{SHARP}/.github/workflows/skia-sync-merge.yml@refs/heads/main",
            "GITHUB_EVENT_NAME": "issue_comment", "GITHUB_ACTOR": "maintainer",
            "GITHUB_TRIGGERING_ACTOR": "viewer",
        }
        event = {"action": "created", "issue": {"number": 43, "pull_request": {}},
                 "comment": {"body": "/skia-sync-merge", "created_at": PUBLISHED_AT,
                             "user": {"type": "User", "login": env["GITHUB_ACTOR"]}}}

        def permission(endpoint):
            return {"permission": "read" if "/viewer/" in endpoint else "write"}

        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "event.json"
            path.write_text(json.dumps(event))
            with patch.object(landing, "api", side_effect=permission) as api:
                with self.assertRaisesRegex(ValueError, "viewer cannot authorize"):
                    landing.authorize({**env, "GITHUB_EVENT_PATH": str(path)})
                self.assertIn(call(f"repos/{SHARP}/collaborators/viewer/permission"), api.call_args_list)

    def test_comment_authorization_rejects_commenters_without_write_access(self):
        for role in ("read", "triage", "none"):
            with self.subTest(role=role), tempfile.TemporaryDirectory() as temp:
                env = {
                    "GITHUB_WORKFLOW_REF": f"{SHARP}/.github/workflows/skia-sync-merge.yml@refs/heads/main",
                    "GITHUB_EVENT_NAME": "issue_comment", "GITHUB_ACTOR": "contributor",
                }
                event = {"action": "created", "issue": {"number": 43, "pull_request": {}},
                         "comment": {"body": "/skia-sync-merge", "created_at": PUBLISHED_AT,
                                     "user": {"type": "User", "login": "contributor"}}}
                path = Path(temp) / "event.json"
                path.write_text(json.dumps(event))
                with patch.object(landing, "api", return_value={"permission": role}):
                    with self.assertRaisesRegex(ValueError, "contributor cannot authorize"):
                        landing.authorize({**env, "GITHUB_EVENT_PATH": str(path)})

    def test_workflow_authorizes_before_exposing_the_landing_secret(self):
        import yaml
        workflow = Path(__file__).resolve().parents[5] / ".github/workflows/skia-sync-merge.yml"
        steps = yaml.safe_load(workflow.read_text())["jobs"]["land"]["steps"]
        secret_steps = [i for i, step in enumerate(steps) if "secrets." in str(step.get("env"))]
        gate = next(i for i, step in enumerate(steps) if "--authorize-only" in step.get("run", ""))
        self.assertEqual("${{ github.token }}", steps[gate]["env"]["GH_TOKEN"])
        self.assertTrue(secret_steps)
        self.assertLess(gate, min(secret_steps))
