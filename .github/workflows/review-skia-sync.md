---
name: "Sync - Skia Review"
run-name: "Skia review ${{ inputs.skia_head }}-${{ inputs.skiasharp_head }}"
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
  bots: [github-actions]
  report-blocked-version: false
if: github.ref == 'refs/heads/main'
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
    if: steps.evidence.outputs.digest != ''
    env:
      EVIDENCE_DIGEST: ${{ steps.evidence.outputs.digest }}
    run: |
      python3 "$RUNNER_TEMP/trusted-skia-review/scripts/automated_review.py" finalize \
        /tmp/gh-aw/agent/skia-review-evidence/raw-results.json \
        /tmp/gh-aw/agent/skia-review-annotations.json \
        "$RUNNER_TEMP/skia-review-handoff/agent/skia-sync" "$EVIDENCE_DIGEST"
  - name: Upload the validated report
    if: steps.evidence.outputs.digest != ''
    uses: actions/upload-artifact@v7.0.2
    with:
      name: skia-sync-review
      path: ${{ runner.temp }}/skia-review-handoff/
      if-no-files-found: error
---

# Sync - Skia Review

Follow the automated review instructions in `review-skia-update`. Use the prepared
evidence to write review annotations only, then emit `noop` to indicate no GitHub
mutation was requested. If preparation intentionally skipped the pair, emit
`noop` and leave no report. Never approve, merge, or modify a PR.
