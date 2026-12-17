---
description: "Triage a SkiaSharp issue: classify, label, and update the backlog project board."
engine:
  id: copilot
# Triage needs reliable code and issue reasoning, but its schema and validation
# gates make Terra the balanced choice.
model: gpt-5.6-terra
on:
  schedule: daily
  workflow_dispatch:
    inputs:
      issue_number:
        description: "Issue number to triage (leave blank for auto-select)"
        required: false
        type: string
  skip-if-no-match: "is:issue is:open -label:triage/triaged -label:agentic-workflows"
  skip-bots: [github-actions, copilot, dependabot]
  roles: all
  permissions:
    issues: read
  steps:
    - name: Select issue to triage
      id: find-issue
      env:
        INPUT_ISSUE: ${{ github.event.inputs.issue_number }}
        GH_TOKEN: ${{ github.token }}
      run: |
        if [ -n "$INPUT_ISSUE" ]; then
          echo "issue_number=$INPUT_ISSUE" >> "$GITHUB_OUTPUT"
          exit 0
        fi
        CUTOFF=$(date -u -d '1 hour ago' +%Y-%m-%dT%H:%M:%SZ)
        ISSUE=$(gh issue list --repo "$GITHUB_REPOSITORY" \
          --state open \
          --search "-label:triage/triaged -label:agentic-workflows created:<${CUTOFF} sort:comments-desc" \
          --json number --limit 1 --jq '.[0].number')
        if [ -z "$ISSUE" ] || [ "$ISSUE" = "null" ]; then
          echo "::notice::No untriaged issues older than 1 hour"
          exit 1
        fi
        echo "issue_number=$ISSUE" >> "$GITHUB_OUTPUT"
jobs:
  pre-activation:
    outputs:
      issue_number: ${{ steps.find-issue.outputs.issue_number }}
if: needs.pre_activation.outputs.find-issue_result == 'success'
concurrency:
  job-discriminator: ${{ github.run_id }}
steps:
  - name: Redirect step summary into agent-writable directory
    run: |
      mkdir -p /tmp/gh-aw/agent
      touch /tmp/gh-aw/agent/step-summary.md
      rm -f /tmp/gh-aw/agent-step-summary.md
      ln -s /tmp/gh-aw/agent/step-summary.md /tmp/gh-aw/agent-step-summary.md
pre-agent-steps:
  - name: Set up Python
    uses: actions/setup-python@v7.1.0
    with:
      python-version: "3.13"
  - name: Install triage validation and rendering dependencies
    run: python3 -m pip install --requirement .agents/skills/issue-triage/scripts/requirements.txt
tools:
  github:
    toolsets: [issues]
    allowed-repos: ["mono/skiasharp", "mono/skia", "google/skia"]
    min-integrity: none
  edit:
  bash: ["gh", "python3", "jq", "cat", "cp", "find", "git", "grep", "head", "ls", "mkdir", "printf", "rg", "tail", "test"]
permissions:
  contents: read
  issues: read
network:
  allowed:
    - defaults
    - python
safe-outputs:
  add-labels:
    max: 12
    target: "*"
  update-project:
    project: "https://github.com/orgs/mono/projects/1"
    max: 1
    github-token: ${{ secrets.GH_AW_WRITE_PROJECT_TOKEN }}
# The compiler-generated `agent` artifact lists explicit files, so it no longer carries
# /tmp/gh-aw/agent/ai-triage/. Publish the triage reports in a dedicated `aw-data`
# artifact that persist-aw-data.yml downloads. The `agent/<key>/` layout and the
# manifest at the artifact root keep the paths persist-aw-data.yml expects.
post-steps:
  - name: Stage triage reports for aw-data
    run: |
      set -euo pipefail
      STAGE="$RUNNER_TEMP/aw-data"
      rm -rf "$STAGE"
      mkdir -p "$STAGE/agent/ai-triage"
      for SRC in /tmp/gh-aw/agent/ai-triage "$GITHUB_WORKSPACE/output/ai-triage"; do
        [ -d "$SRC" ] || continue
        for DIR in "$SRC"/*/; do
          NUM=$(basename "$DIR")
          [[ "$NUM" =~ ^[0-9]+$ ]] || continue
          [ -e "$STAGE/agent/ai-triage/$NUM" ] && continue
          if [ ! -f "$DIR/triage.json" ]; then
            echo "::warning::Skipping ai-triage/$NUM: triage.json is missing"
            continue
          fi
          if ! jq -e --argjson n "$NUM" '.meta.number == $n' "$DIR/triage.json" >/dev/null; then
            echo "::warning::Skipping ai-triage/$NUM: triage.json is not valid JSON for issue #$NUM"
            continue
          fi
          mkdir -p "$STAGE/agent/ai-triage/$NUM"
          for FILE in triage.json triage.md triage.html; do
            if [ -f "$DIR/$FILE" ]; then cp "$DIR/$FILE" "$STAGE/agent/ai-triage/$NUM/"; fi
          done
        done
      done
      ITEMS=$(find "$STAGE/agent/ai-triage" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort -n | paste -sd, -)
      if [ -z "$ITEMS" ]; then
        echo "::warning::No triage reports were produced for aw-data"
        exit 0
      fi
      printf '{"run_id":"%s","ai-triage":[%s]}\n' "$GITHUB_RUN_ID" "$ITEMS" > "$STAGE/aw-data-manifest.json"
      find "$STAGE" -type f | sort
  - name: Upload aw-data artifact
    uses: actions/upload-artifact@v7.0.2
    with:
      name: aw-data
      path: ${{ runner.temp }}/aw-data
      if-no-files-found: ignore
---

# Sync - Issue Triage

Triage issue **#${{ needs.pre_activation.outputs.issue_number }}** using the issue-triage skill, then apply labels and update the SkiaSharp Backlog project board.

## Step 1 — Run the issue-triage skill

Read and follow the instructions in `.agents/skills/issue-triage/SKILL.md` to triage issue #${{ needs.pre_activation.outputs.issue_number }}.

Complete all phases (Setup → Investigate → Analyze → Workarounds → Validate → Persist).
Python, Jinja2, and jsonschema are already installed by the host; verify imports
instead of running the skill's pip install command inside the agent sandbox.

After Phase 6 completes, read the persisted triage JSON at
`output/ai-triage/${{ needs.pre_activation.outputs.issue_number }}/triage.json`.

## Step 2 — Apply labels from classification

Read the triage JSON file and extract the classification labels. Apply each label to the issue:

- `classification.type.value` — the issue type label (e.g. `type/bug`)
- `classification.area.value` — the component area label (e.g. `area/SkiaSharp`)
- Each entry in `classification.platforms[]` — platform labels (e.g. `os/Android`)
- Each entry in `classification.backends[]` — backend labels (e.g. `backend/Metal`)
- Each entry in `classification.tenets[]` — quality tenet labels (e.g. `tenet/compatibility`)
- Each entry in `classification.perf[]` — performance sub-type labels (e.g. `perf/memory-leak`). Whenever `perf[]` is non-empty, ensure `tenet/performance` is also applied (it should already be present in `tenets[]`).
- `classification.partner` — partner label if present (e.g. `partner/maui`)

After applying classification labels, also add the `triage/triaged` label to mark the issue as processed.

Only apply labels that are non-null and non-empty. Skip any classification field that is absent or null.

Each `add_labels` call accepts at most 10 labels; a larger call is rejected entirely. When more than 10 labels apply, split them across multiple `add_labels` calls with no more than 10 labels per call.

## Step 3 — Update project board fields

Read the triage JSON and update the issue in the **SkiaSharp Backlog** project (https://github.com/orgs/mono/projects/1) with these custom fields:

| Project Field | JSON Path | Notes |
|--------------|-----------|-------|
| Severity | `evidence.bugSignals.severity` | SINGLE_SELECT: critical, high, medium, low. Skip if null. |
| Suggested Action | `output.actionability.suggestedAction` | SINGLE_SELECT: needs-investigation, close-as-fixed, etc. |
| Confidence | `output.actionability.confidence` | NUMBER: 0.0–1.0. |
| Repro Quality | `evidence.bugSignals.reproQuality` | SINGLE_SELECT: complete, partial, none. Skip if null. |
| Error Type | `evidence.bugSignals.errorType` | SINGLE_SELECT: crash, exception, wrong-output, etc. Skip if null. |
| Triage Summary | `analysis.summary` | TEXT: root cause hypothesis. Truncate to 1024 chars. |
| Suggested Repro Platform | `output.actionability.suggestedReproPlatform` | SINGLE_SELECT: linux, macos, windows. Skip if null. |

The `update-project` safe output auto-creates missing SINGLE_SELECT options — no need to pre-create values.

Use `content_type: "issue"` and issue number `${{ needs.pre_activation.outputs.issue_number }}` to identify the item.

Only include fields that have non-null values in the triage JSON. Omit any field where the source value is null or absent.

## Step 4 — Upload triage reports and write step summary

Copy the triage output files into `/tmp/gh-aw/agent/ai-triage/{number}/` so the host can publish them in the workflow's `aw-data` artifact and persist them to the `aw-data` branch. Then write the Markdown report to the step summary so it's visible on the Actions run page without downloading artifacts.

```bash
NUM=${{ needs.pre_activation.outputs.issue_number }}
mkdir -p /tmp/gh-aw/agent/ai-triage/$NUM
cp output/ai-triage/$NUM/triage.json /tmp/gh-aw/agent/ai-triage/$NUM/
cp output/ai-triage/$NUM/triage.md /tmp/gh-aw/agent/ai-triage/$NUM/
cp output/ai-triage/$NUM/triage.html /tmp/gh-aw/agent/ai-triage/$NUM/
cat output/ai-triage/$NUM/triage.md >> /tmp/gh-aw/agent/step-summary.md
```

**IMPORTANT:** Write to the literal path `/tmp/gh-aw/agent/step-summary.md` — this file is symlinked to the step summary. Do NOT use `$GITHUB_STEP_SUMMARY` as it resolves to an inaccessible path.

All three files MUST be copied into `/tmp/gh-aw/agent/ai-triage/{number}/` and the markdown MUST be appended to `/tmp/gh-aw/agent/step-summary.md`. Verify they exist before finishing.
