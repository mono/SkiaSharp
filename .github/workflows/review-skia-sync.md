---
name: "Sync - Skia Review"
run-name: "Skia review ${{ inputs.skia_pr }}/${{ inputs.skiasharp_pr }} ${{ inputs.skia_head }}-${{ inputs.skiasharp_head }}"
description: "Review the exact Skia and SkiaSharp commits published by upstream sync."
intent: "Give maintainers an evidence-backed review of each published Skia sync pair without manual preparation."
on:
  workflow_dispatch:
    inputs:
      skia_pr:
        description: "Skia PR number"
        required: true
        type: string
      skiasharp_pr:
        description: "SkiaSharp PR number"
        required: true
        type: string
      skia_head:
        description: "Published Skia head SHA"
        required: true
        type: string
      skiasharp_head:
        description: "Published SkiaSharp head SHA"
        required: true
        type: string
      milestone:
        description: "Resolved Chrome milestone number"
        required: true
        type: string
      force:
        description: "Review again even if this pair was already reviewed (stale pairs are always skipped)"
        required: false
        type: boolean
        default: false
  bots: [github-actions]
  report-blocked-version: false
  # Pre-activation gate: a stale, already published, or already uploaded pair skips
  # the agent job, so every agent run yields exactly one report for persist-aw-data.
  # `force` re-reviews a published or uploaded pair; a stale pair is still skipped.
  steps:
    - name: Check out the review gate
      uses: actions/checkout@v7.0.1
      with:
        sparse-checkout: .agents/skills/review-skia-update/scripts
        persist-credentials: false
    - name: Check whether the pair still needs a review
      id: gate
      env:
        GH_TOKEN: ${{ github.token }}
        SKIA_PR: ${{ inputs.skia_pr }}
        SKIASHARP_PR: ${{ inputs.skiasharp_pr }}
        SKIA_HEAD: ${{ inputs.skia_head }}
        SKIASHARP_HEAD: ${{ inputs.skiasharp_head }}
        FORCE: ${{ inputs.force }}
      run: |
        FORCE_FLAG=""
        if [ "$FORCE" = "true" ]; then FORCE_FLAG="--force"; fi
        python3 .agents/skills/review-skia-update/scripts/automated_review.py gate \
          "$SKIA_PR" "$SKIASHARP_PR" "$SKIA_HEAD" "$SKIASHARP_HEAD" $FORCE_FLAG
jobs:
  pre-activation:
    outputs:
      skip: ${{ steps.gate.outputs.skip }}
  comment:
    name: Post advisory Skia review comment
    runs-on: ubuntu-latest
    needs: [agent, detection]
    if: >-
      github.repository == 'dotnet/SkiaSharp' &&
      needs.agent.result == 'success' &&
      needs.detection.result == 'success' &&
      needs.detection.outputs.detection_conclusion != 'failure'
    permissions:
      contents: read
      pull-requests: write
    concurrency:
      group: skia-review-comment-${{ inputs.skiasharp_pr }}
      queue: max
    steps:
      - name: Check out trusted comment script
        id: checkout
        continue-on-error: true
        uses: actions/checkout@v7.0.1
        with:
          sparse-checkout: |
            .agents/skills/review-skia-update
            .github/scripts/skia_sync_review_comment.py
          persist-credentials: false
      - name: Download the validated report
        id: download
        if: steps.checkout.outcome == 'success'
        continue-on-error: true
        uses: actions/download-artifact@v8.0.2
        with:
          name: aw-data-${{ github.run_attempt }}
          path: ${{ runner.temp }}/review-artifact
      # Only main runs post; branch (test) runs write the comment to the job summary.
      - name: Post or update the advisory comment
        id: notify
        if: steps.download.outcome == 'success'
        continue-on-error: true
        env:
          GH_TOKEN: ${{ github.token }}
          PREVIEW: ${{ github.ref != 'refs/heads/main' }}
        run: |
          python3 -m venv "$RUNNER_TEMP/skia-review-venv"
          PYTHON="$RUNNER_TEMP/skia-review-venv/bin/python"
          "$PYTHON" -m pip install --quiet jsonschema
          PREVIEW_FLAG=""
          if [ "$PREVIEW" = "true" ]; then PREVIEW_FLAG="--preview"; fi
          "$PYTHON" .github/scripts/skia_sync_review_comment.py \
            "$RUNNER_TEMP/review-artifact/skia-sync" $PREVIEW_FLAG
      - name: Report comment delivery failure
        if: steps.notify.outcome != 'success'
        run: echo "::warning::The Skia review comment could not be delivered. The report can still be published."
# Branch runs are test runs: they review and preview the comment, but persist-aw-data
# only publishes main runs and the comment job only posts from main.
if: needs.pre_activation.outputs.skip == 'false'
concurrency:
  group: skia-review-${{ inputs.skia_head }}-${{ inputs.skiasharp_head }}
  cancel-in-progress: false
  job-discriminator: ${{ github.run_id }}
permissions:
  actions: read
  contents: read
  pull-requests: read
checkout:
  - fetch-depth: 0
skills:
  - .agents/skills/review-skia-update
tools:
  bash: ["cat", "git", "head", "jq", "ls", "rg", "sed"]
  edit:
network:
  allowed: []
safe-outputs:
  create-issue: false
  report-failure-as-issue: false
  noop:
    report-as-issue: false
  report-incomplete:
    create-issue: false
  report-missing-tool:
    create-issue: false
  report-missing-data:
    create-issue: false
  threat-detection:
    continue-on-error: false
    report-as-issue: false
steps:
  - name: Set up Python
    uses: actions/setup-python@v7.1.0
    with:
      python-version: "3.13"
  - name: Install report validation dependency
    run: python3 -m pip install jsonschema
  - name: Resolve the trusted companion SDK pin
    id: sdk
    env:
      GH_TOKEN: ${{ github.token }}
      SKIASHARP_PR: ${{ inputs.skiasharp_pr }}
    run: python3 .agents/skills/review-skia-update/scripts/automated_review.py sdk "$SKIASHARP_PR"
  - name: Set up trusted .NET SDK
    uses: actions/setup-dotnet@v6.0.0
    with:
      dotnet-version: ${{ steps.sdk.outputs.version }}
  - name: Prepare pinned review evidence
    id: evidence
    env:
      GH_TOKEN: ${{ github.token }}
      SKIA_PR: ${{ inputs.skia_pr }}
      SKIASHARP_PR: ${{ inputs.skiasharp_pr }}
      SKIA_HEAD: ${{ inputs.skia_head }}
      SKIASHARP_HEAD: ${{ inputs.skiasharp_head }}
      MILESTONE: ${{ inputs.milestone }}
    run: |
      cp -a .agents/skills/review-skia-update "$RUNNER_TEMP/trusted-skia-review"
      python3 .agents/skills/review-skia-update/scripts/automated_review.py prepare \
        /tmp/gh-aw/agent/skia-review-evidence \
        "$SKIA_PR" "$SKIASHARP_PR" "$SKIA_HEAD" "$SKIASHARP_HEAD" "$MILESTONE"
  - name: Keep preparation diagnostics
    if: failure() && steps.evidence.outcome == 'failure'
    uses: actions/upload-artifact@v7.0.2
    with:
      name: skia-sync-review-diagnostics
      path: /tmp/gh-aw/agent/skia-review-evidence/
      if-no-files-found: ignore
post-steps:
  - name: Validate and stage the skill's report
    id: reviewed-data
    env:
      EVIDENCE_DIGEST: ${{ steps.evidence.outputs.digest }}
    run: |
      # Stage outside the agent's mounts; no agent-written files go directly into this artifact.
      REPORT_ROOT=$(mktemp -d "$RUNNER_TEMP/skia-review-data.XXXXXX")
      python3 "$RUNNER_TEMP/trusted-skia-review/scripts/automated_review.py" finalize \
        /tmp/gh-aw/agent/skia-review-evidence/raw-results.json \
        /tmp/gh-aw/agent/skia-review-annotations.json \
        "$REPORT_ROOT/skia-sync" "$EVIDENCE_DIGEST"
      echo "path=$REPORT_ROOT" >> "$GITHUB_OUTPUT"
  - name: Upload aw-data artifact
    uses: actions/upload-artifact@v7.0.2
    with:
      name: aw-data-${{ github.run_attempt }}
      path: ${{ steps.reviewed-data.outputs.path }}
      if-no-files-found: error
---

# Sync - Skia Review

Follow the automated review instructions in `review-skia-update`. Use the prepared
evidence to write review annotations only, then emit `noop` to indicate no GitHub
mutation was requested. Stop after writing annotations; a trusted post-step
validates them and produces the report. Never approve, merge, or modify a PR.
