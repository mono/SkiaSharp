"""Exercise the persistence workflow's resolver with GitHub run metadata."""

import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

import yaml


WORKFLOW = Path(__file__).resolve().parents[2] / "workflows/persist-aw-data.yml"
RUN = {
    "name": "Skia review 502/6076 reviewed-heads",
    "path": ".github/workflows/review-skia-sync.lock.yml",
    "conclusion": "success",
    "run_attempt": 1,
    "head_branch": "main",
    "head_repository": {"full_name": "dotnet/SkiaSharp"},
}
MOCK_GH = r"""
gh() {
    case "$*" in
        'api repos/dotnet/SkiaSharp/actions/runs/50360765356')
            printf '%s\n' "$RUN_METADATA" ;;
        'api repos/dotnet/SkiaSharp/actions/runs/50360765356/attempts/'*)
            printf '%s\n' "$ATTEMPT_METADATA" ;;
        'api --paginate repos/dotnet/SkiaSharp/actions/runs/50360765356/attempts/'*/jobs?per_page=100' --jq '*)
            jq -r "$5" <<< "$ATTEMPT_JOBS" ;;
        'api --paginate repos/dotnet/SkiaSharp/actions/runs/50360765356/artifacts?per_page=100 --jq '*)
            jq -r "$5" <<< "$ARTIFACT_METADATA" ;;
        *)
            printf 'Unexpected gh request: %s\n' "$*" >&2
            return 1 ;;
    esac
}
"""

ATTEMPT = {"run_attempt": 1, "conclusion": "success"}
JOBS = {"jobs": [{"name": "agent", "conclusion": "success"}]}
ARTIFACTS = {"artifacts": [{"id": 777, "name": "aw-data-1", "expired": False}]}


class PersistAwDataWorkflowTests(unittest.TestCase):
    def resolve(self, event, *, input_url=None, event_attempt="1", attempt=ATTEMPT, artifacts=ARTIFACTS, **overrides):
        run = {**RUN, **overrides}
        steps = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))["jobs"]["persist"]["steps"]
        resolver = next(step["run"] for step in steps if step.get("id") == "resolve")
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "output"
            output.touch()
            result = subprocess.run(
                ["bash", "--noprofile", "--norc", "-eo", "pipefail", "-c", MOCK_GH + resolver],
                env={
                    **os.environ,
                    "EVENT_NAME": event,
                    "GITHUB_REPOSITORY": "dotnet/SkiaSharp",
                    "GITHUB_OUTPUT": str(output),
                    "INPUT_URL": input_url or "https://github.com/dotnet/SkiaSharp/actions/runs/50360765356",
                    "WR_ID": "50360765356",
                    "WR_ATTEMPT": event_attempt,
                    "RUN_METADATA": json.dumps(run),
                    "ATTEMPT_METADATA": json.dumps(attempt),
                    "ATTEMPT_JOBS": json.dumps(JOBS),
                    "ARTIFACT_METADATA": json.dumps(artifacts),
                },
                capture_output=True,
                text=True,
                timeout=10,
            )
            return result, output.read_text(encoding="utf-8").splitlines()

    def test_selects_skia_review_even_when_run_name_is_a_dynamic_title(self):
        for event in ("workflow_run", "workflow_dispatch"):
            with self.subTest(event=event):
                result, outputs = self.resolve(event)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                self.assertCountEqual([
                    "run_id=50360765356",
                    "run_attempt=1",
                    "artifact_id=777",
                    "data_key=skia-sync",
                    "index_script=.github/scripts/build-skia-sync-index.py",
                ], outputs)

    def test_manual_replay_can_pin_a_specific_attempt(self):
        result, outputs = self.resolve(
            "workflow_dispatch",
            input_url="https://github.com/dotnet/SkiaSharp/actions/runs/50360765356/attempts/2",
            attempt={"run_attempt": 2, "conclusion": "success"},
            artifacts={"artifacts": [{"id": 888, "name": "aw-data-2", "expired": False}]},
            run_attempt=3,
        )
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("run_attempt=2", outputs)
        self.assertIn("artifact_id=888", outputs)

    def test_queued_event_uses_the_completed_attempt_even_after_a_rerun(self):
        result, outputs = self.resolve(
            "workflow_run",
            run_attempt=2,
            conclusion=None,
            artifacts={"artifacts": [*ARTIFACTS["artifacts"], {"id": 888, "name": "aw-data-2", "expired": False}]},
        )
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("run_attempt=1", outputs)
        self.assertIn("artifact_id=777", outputs)

    def test_automatic_persistence_does_not_infer_a_missing_event_attempt(self):
        result, outputs = self.resolve("workflow_run", event_attempt="")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("Could not resolve a valid workflow attempt", result.stdout)
        self.assertEqual([], outputs)

    def test_partial_rerun_cannot_publish_an_earlier_attempts_artifact(self):
        result, outputs = self.resolve(
            "workflow_run",
            event_attempt="2",
            run_attempt=2,
            attempt={"run_attempt": 2, "conclusion": "success"},
        )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("No unexpired aw-data-2 artifact", result.stdout)
        self.assertEqual([], outputs)

    def test_attempt_jobs_and_artifacts_cannot_be_taken_from_another_attempt(self):
        result, outputs = self.resolve(
            "workflow_dispatch",
            input_url="https://github.com/dotnet/SkiaSharp/actions/runs/50360765356/attempts/2",
            attempt={"run_attempt": 1, "conclusion": "success"},
            run_attempt=2,
        )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("did not succeed", result.stdout)
        self.assertEqual([], outputs)

    def test_accepts_legacy_artifact_only_for_an_unrerun_first_attempt(self):
        result, outputs = self.resolve(
            "workflow_dispatch",
            artifacts={"artifacts": [{"id": 777, "name": "aw-data", "expired": False}]},
        )
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("artifact_id=777", outputs)

        result, outputs = self.resolve(
            "workflow_dispatch",
            input_url="https://github.com/dotnet/SkiaSharp/actions/runs/50360765356/attempts/1",
            attempt={"run_attempt": 1, "conclusion": "success"},
            artifacts={"artifacts": [{"id": 777, "name": "aw-data", "expired": False}]},
            run_attempt=2,
        )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("No unexpired aw-data-1 artifact", result.stdout)
        self.assertEqual([], outputs)

    def test_workflow_title_cannot_authorize_an_unmapped_path(self):
        result, outputs = self.resolve(
            "workflow_dispatch", name="Sync - Skia Review", path=".github/workflows/other.yml"
        )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("No data-key mapping for workflow path", result.stdout)
        self.assertEqual([], outputs)

    def test_manual_skia_replay_requires_a_successful_main_run_from_this_repo(self):
        for overrides in (
            {"head_branch": "preview"},
            {"head_repository": {"full_name": "example/SkiaSharp"}},
        ):
            with self.subTest(overrides=overrides):
                result, outputs = self.resolve("workflow_dispatch", **overrides)
                self.assertNotEqual(0, result.returncode)
                self.assertIn("Only successful main-branch Skia review runs", result.stdout)
                self.assertEqual([], outputs)
