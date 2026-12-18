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
    "head_branch": "main",
    "head_repository": {"full_name": "dotnet/SkiaSharp"},
}
MOCK_GH = r"""
gh() {
    case "$*" in
        'api repos/dotnet/SkiaSharp/actions/runs/50360765356')
            printf '%s\n' "$RUN_METADATA" ;;
        'api --paginate repos/dotnet/SkiaSharp/actions/runs/50360765356/jobs?per_page=100 --jq '*)
            jq -r "$5" <<< '{"jobs":[{"name":"agent","conclusion":"success"}]}' ;;
        *)
            printf 'Unexpected gh request: %s\n' "$*" >&2
            return 1 ;;
    esac
}
"""


class PersistAwDataWorkflowTests(unittest.TestCase):
    def resolve(self, trigger, **overrides):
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
                    "EVENT_NAME": trigger,
                    "GITHUB_REPOSITORY": "dotnet/SkiaSharp",
                    "GITHUB_OUTPUT": str(output),
                    "INPUT_URL": "https://github.com/dotnet/SkiaSharp/actions/runs/50360765356",
                    "WR_ID": "50360765356",
                    "RUN_METADATA": json.dumps(run),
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
                self.assertCountEqual(["run_id=50360765356", "data_key=skia-sync"], outputs)

    def test_manual_replay_cannot_publish_a_review_from_a_branch(self):
        result, outputs = self.resolve("workflow_dispatch", head_branch="feature")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("Only successful main-branch Skia review runs", result.stdout)
        self.assertEqual([], outputs)

    def test_only_main_dispatch_can_publish_merge_messages(self):
        merge_workflow = ".github/workflows/skia-sync-messages.lock.yml"
        result, outputs = self.resolve("workflow_run", path=merge_workflow, event="workflow_dispatch")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertCountEqual(["run_id=50360765356", "data_key=skia-sync-messages"], outputs)
        for overrides in ({"head_branch": "feature"}, {"event": "pull_request"}):
            with self.subTest(**overrides):
                run = {"path": merge_workflow, "event": "workflow_dispatch", **overrides}
                result, outputs = self.resolve("workflow_dispatch", **run)
                self.assertNotEqual(0, result.returncode)
                self.assertIn("Only successful main-branch Skia merge-message dispatch runs", result.stdout)
                self.assertEqual([], outputs)

    def test_workflow_title_cannot_authorize_an_unmapped_path(self):
        result, outputs = self.resolve(
            "workflow_dispatch", name="Sync - Skia Review", path=".github/workflows/other.yml"
        )
        self.assertNotEqual(0, result.returncode)
        self.assertIn("No data-key mapping for workflow path", result.stdout)
        self.assertEqual([], outputs)
