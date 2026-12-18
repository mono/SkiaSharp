#!/usr/bin/env python3
"""Regression tests for the auto-Skia-sync dispatch and host bootstrap."""

from __future__ import annotations

from pathlib import Path
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

import yaml


WORKFLOW = (
    Path(__file__).resolve().parents[2] / "workflows" / "auto-skia-sync.md"
)
COMPILED_WORKFLOW = WORKFLOW.with_suffix(".lock.yml")


class AutoSkiaSyncWorkflowTests(unittest.TestCase):
    def test_config_archive_surrounds_artifact_transport_and_runtime_restoration(self):
        compiled = yaml.safe_load(COMPILED_WORKFLOW.read_text(encoding="utf-8"))
        steps = compiled["jobs"]["agent"]["steps"]
        names = [step.get("name") for step in steps]
        extract = names.index("Extract trusted agent configuration")
        self.assertGreater(extract, names.index("Download activation artifact"))
        self.assertLess(extract, names.index("Restore agent config folders from base branch"))
        self.assertLess(extract, names.index("Prepare Skia checkout"))
        self.assertLess(extract, names.index("Install native build dependencies"))
        activation = compiled["jobs"]["activation"]["steps"]
        names = [step.get("name") for step in activation]
        archive = names.index("Archive trusted agent configuration")
        self.assertGreater(archive, names.index("Save agent config folders for base branch restoration"))
        self.assertLess(archive, names.index("Upload activation artifact"))
        checkout = next(step for step in activation if step.get("name") == "Checkout .github and .agents folders")
        self.assertNotIn("ref", checkout["with"])
        snapshot = next(step for step in activation if step.get("name") == "Save agent config folders for base branch restoration")
        self.assertEqual(".agents .github", snapshot["env"]["GH_AW_AGENT_FOLDERS"])
        self.assertEqual("AGENTS.md", snapshot["env"]["GH_AW_AGENT_FILES"])

    def test_dispatch_inputs_keep_target_before_optional_branch(self):
        for path, expected in (
            (WORKFLOW, ["target", "target_branch"]),
            (COMPILED_WORKFLOW, ["aw_context", "target", "target_branch"]),
        ):
            with self.subTest(workflow=path.name):
                workflow = path.read_text(encoding="utf-8")
                dispatch = re.search(
                    r"(?m)^  workflow_dispatch:\n    inputs:\n"
                    r"((?:[ \t]+[^\n]*\n)+)",
                    workflow,
                )
                self.assertIsNotNone(dispatch)
                inputs = re.findall(r"(?m)^      (\w+):", dispatch.group(1))
                self.assertEqual(expected, inputs)
                self.assertEqual(sorted(inputs), inputs)

    def test_target_branch_reaches_both_detection_steps_and_concurrency(self):
        for path in (WORKFLOW, COMPILED_WORKFLOW):
            with self.subTest(workflow=path.name):
                workflow = path.read_text(encoding="utf-8")
                self.assertEqual(
                    3,
                    len(re.findall(
                        r"(?m)^\s+SYNC_BASE_BRANCH: "
                        r"\$\{\{ github\.event\.inputs\.target_branch \}\}$",
                        workflow,
                    )),
                )
                self.assertIn(
                    "group: skia-upstream-sync-${{ "
                    "github.event.inputs.target_branch || 'auto' }}",
                    workflow,
                )
                self.assertNotIn("github.event.inputs.base_branch", workflow)

    def test_publication_preserves_history_and_isolates_the_write_token(self):
        lines = WORKFLOW.read_text(encoding="utf-8").splitlines()
        workflow = yaml.safe_load("\n".join(lines[1:lines.index("---", 1)]))
        publisher = workflow["jobs"]["publish-sync"]
        steps = publisher["steps"]
        publish = next(step for step in steps if step.get("id") == "publish")
        self.assertEqual("${{ secrets.SKIASHARP_AUTOBUMP_TOKEN }}", publish["env"]["GH_TOKEN"])
        self.assertEqual([publish], [step for step in steps if "secrets." in str(step.get("env"))])
        for target in ("review-skia-sync.lock.yml", "skia-sync-messages.lock.yml"):
            dispatch = next(step for step in steps if f"gh workflow run {target}" in step.get("run", ""))
            self.assertEqual("${{ github.token }}", dispatch["env"]["GH_TOKEN"])
            self.assertLess(steps.index(publish), steps.index(dispatch))
        self.assertEqual("write", publisher["permissions"]["actions"])
        self.assertEqual("${{ github.sha }}", steps[0]["with"]["ref"])
        self.assertFalse(steps[0]["with"]["persist-credentials"])
        for key in ("env", "steps", "pre-agent-steps", "post-steps"):
            self.assertNotIn("secrets.", str(workflow.get(key, {})))
        self.assertNotIn("create-pull-request", workflow["safe-outputs"])
        self.assertNotIn("jobs", workflow["safe-outputs"])
        compiled = yaml.safe_load(COMPILED_WORKFLOW.read_text(encoding="utf-8"))
        self.assertNotIn("SKIASHARP_AUTOBUMP_TOKEN", str(compiled["jobs"]["agent"]))
        self.assertIn("publish-sync", compiled["jobs"])

    def test_target_toolchain_is_provisioned_before_agent_and_flagged_before_packaging(self):
        compiled = yaml.safe_load(COMPILED_WORKFLOW.read_text(encoding="utf-8"))
        steps = compiled["jobs"]["agent"]["steps"]
        names = [step.get("name") for step in steps]
        provision = names.index("Provision target .NET toolchain")
        self.assertLess(names.index("Prepare Skia checkout"), provision)
        self.assertLess(provision, names.index("Install native build dependencies"))
        self.assertIn("./eng/common/dotnet.sh --version", steps[provision]["run"])
        self.assertIn("-File ./scripts/infra/managed/install-dotnet-workloads.ps1", steps[provision]["run"])
        self.assertIn('-WorkloadSetVersion "$SKIA_SYNC_DOTNET_WORKLOAD" -Workloads android', steps[provision]["run"])
        self.assertIn('>> "$GITHUB_PATH"', steps[provision]["run"])
        self.assertFalse(any("actions/setup-dotnet@" in step.get("uses", "") for step in steps))
        self.assertFalse(any("workload install" in step.get("run", "") for step in steps))
        finalize = names.index("Finalize sync metadata")
        self.assertLess(finalize, names.index("Package sync branches and validation reports"))
        self.assertIn('git diff --name-only "$SKIA_SYNC_PARENT_BASE_SHA" HEAD', steps[finalize]["run"])

    def test_committed_toolchain_pins_fail_and_project_changes_are_flagged(self):
        compiled = yaml.safe_load(COMPILED_WORKFLOW.read_text(encoding="utf-8"))
        finalize = next(
            step["run"] for step in compiled["jobs"]["agent"]["steps"]
            if step.get("name") == "Finalize sync metadata"
        )
        guard = finalize[finalize.index("# The agent must never edit the target toolchain"):]
        git = lambda *args: subprocess.run(["git", *args], cwd=repo, check=True, capture_output=True, text=True)
        projects = {"samples/Gallery/Gallery.csproj": "<Project />", "source/SkiaSharp.Build.props": "<Project />"}
        cases = {
            "unrelated": ({"binding/SkiaSharp/SKCanvas.cs": "x"}, [], False),
            "projects": (projects, ["samples/Gallery/Gallery.csproj", "source/SkiaSharp.Build.props"], False),
            "global-json": ({"global.json": "{}", **projects}, list(sorted(projects)), True),
            "ci-dotnet": ({
                "scripts/azure-templates-variables.yml": "variables:\n  DOTNET_VERSION: '10.0.401'\n  SKIA_VERSION: '1'\n",
            }, [], True),
            "milestone-metadata": ({
                "scripts/azure-templates-variables.yml": "variables:\n  DOTNET_VERSION: '10.0.203'\n  SKIA_VERSION: '2'\n",
            }, [], False),
        }
        for name, (files, flagged, fails) in cases.items():
            with self.subTest(name), tempfile.TemporaryDirectory() as temp:
                repo = Path(temp) / "repo"
                (repo / "scripts").mkdir(parents=True)
                (repo / "scripts/azure-templates-variables.yml").write_text(
                    "variables:\n  DOTNET_VERSION: '10.0.203'\n  SKIA_VERSION: '1'\n"
                )
                git("init", "-q")
                git("add", ".")
                git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "base")
                base = git("rev-parse", "HEAD").stdout.strip()
                for path, content in files.items():
                    (repo / path).parent.mkdir(parents=True, exist_ok=True)
                    (repo / path).write_text(content)
                git("add", ".")
                git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "sync")
                summary = Path(temp) / "skia-sync-skiasharp-summary.md"
                summary.write_text("## Changes\n")
                result = subprocess.run(
                    ["bash", "-euo", "pipefail", "-c", guard], cwd=repo, capture_output=True, text=True,
                    env=os.environ | {"SKIA_SYNC_PARENT_BASE_SHA": base, "SKIA_SYNC_ARTIFACT_DIR": temp},
                )
                self.assertEqual(1 if fails else 0, result.returncode, result.stdout + result.stderr)
                self.assertEqual(fails, "::error::" in result.stdout)
                body = summary.read_text()
                if flagged:
                    self.assertIn("::warning::", result.stdout)
                    self.assertIn("## Toolchain review", body)
                    self.assertEqual(
                        [f"- {path}" for path in flagged],
                        [line for line in body.splitlines() if line.startswith("- ")],
                    )
                else:
                    self.assertEqual("## Changes\n", body)

    def test_bootstrap_uses_target_and_restores_workflow_config_even_on_workload_failure(self):
        compiled = yaml.safe_load(COMPILED_WORKFLOW.read_text(encoding="utf-8"))
        bootstrap = next(
            step["run"] for step in compiled["jobs"]["agent"]["steps"]
            if step.get("name") == "Provision target .NET toolchain"
        )
        for workload_exit in (0, 37):
            with self.subTest(workload_exit=workload_exit), tempfile.TemporaryDirectory() as temp:
                root = Path(temp).resolve()
                repo = root / "repo"
                common = repo / "eng/common"
                common.mkdir(parents=True)
                source = WORKFLOW.parents[2] / "eng/common"
                for name in ("dotnet.sh", "tools.sh", "pipeline-logging-functions.sh"):
                    shutil.copy2(source / name, common / name)
                installer = "scripts/infra/managed/install-dotnet-workloads.ps1"
                (repo / installer).parent.mkdir(parents=True)
                shutil.copy2(WORKFLOW.parents[2] / installer, repo / installer)
                (repo / "nuget.config").write_text("<configuration />")
                workflow_global = '{"sdk":{"version":"11.0.100"},"tools":{"dotnet":"11.0.100"}}\n'
                (repo / "global.json").write_text(workflow_global)
                (root / "skia-sync-global.json").write_text(
                    '{"sdk":{"version":"10.0.203"},"tools":{"dotnet":"10.0.203"}}'
                )
                # Exercise the real bootstrap with an already installed, isolated SDK.
                sdk = repo / ".dotnet"
                (sdk / "sdk/10.0.203").mkdir(parents=True)
                dotnet = sdk / "dotnet"
                dotnet.write_text(f"""#!{sys.executable}
import json
import os
from pathlib import Path
import sys
config = json.loads(Path("global.json").read_text())
assert config["sdk"]["version"] == "10.0.203"
assert os.environ["DOTNET_INSTALL_DIR"] == str(Path(os.environ["GITHUB_WORKSPACE"]) / ".dotnet")
with open(os.environ["FIXTURE_CALLS"], "a") as log:
    log.write(json.dumps(sys.argv[1:]) + "\\n")
if sys.argv[1:] == ["--version"]:
    print("10.0.203")
elif sys.argv[1:] == ["workload", "install", "android", "--version", "10.0.202",
                      "--configfile", str(Path(os.environ["GITHUB_WORKSPACE"]) / "nuget.config"),
                      "--skip-sign-check"]:
    sys.exit(int(os.environ["FIXTURE_WORKLOAD_EXIT"]))
else:
    raise AssertionError(sys.argv)
""")
                dotnet.chmod(0o755)
                env_file, path_file = root / "env", root / "path"
                calls = root / "calls"
                result = subprocess.run(
                    ["bash", "-c", bootstrap], cwd=repo, capture_output=True, text=True,
                    env=os.environ | {
                        "GITHUB_WORKSPACE": str(repo), "RUNNER_TEMP": str(root),
                        "GITHUB_ENV": str(env_file), "GITHUB_PATH": str(path_file),
                        "SKIA_SYNC_DOTNET_GLOBAL_JSON": str(root / "skia-sync-global.json"),
                        "SKIA_SYNC_DOTNET_SDK": "10.0.203", "SKIA_SYNC_DOTNET_WORKLOAD": "10.0.202",
                        "FIXTURE_CALLS": str(calls), "FIXTURE_WORKLOAD_EXIT": str(workload_exit),
                        "ci": "false",
                    },
                )
                self.assertEqual(0 if workload_exit == 0 else 1, result.returncode, result.stdout + result.stderr)
                self.assertEqual(workflow_global, (repo / "global.json").read_text())
                self.assertEqual([
                    ["--version"], ["--version"], ["--version"],
                    ["workload", "install", "android", "--version", "10.0.202",
                     "--configfile", str(repo / "nuget.config"), "--skip-sign-check"],
                ], [json.loads(line) for line in calls.read_text().splitlines()])
                if workload_exit:
                    self.assertIn(f"Microsoft workload installation failed ({workload_exit})", result.stderr)
                    self.assertFalse(env_file.exists())
                    self.assertFalse(path_file.exists())
                else:
                    self.assertIn(f"DOTNET_ROOT={sdk}\n", env_file.read_text())
                    self.assertIn(f"DOTNET_INSTALL_DIR={sdk}\n", env_file.read_text())
                    self.assertEqual(f"{sdk}\n", path_file.read_text())


if __name__ == "__main__":
    unittest.main()
