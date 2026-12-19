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
# Branch runs are test runs: they review and preview the comment in the run summary,
# but persist-aw-data only publishes main runs and staged comments are never posted.
if: needs.pre_activation.outputs.skip == 'false'
# One review per companion PR at a time, so comment updates land in dispatch order.
concurrency:
  group: skia-review-${{ inputs.skiasharp_pr }}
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
  # The agent posts its review on the companion SkiaSharp PR, after threat detection.
  # Later runs edit this workflow's previous comment on that PR instead of adding one.
  add-comment:
    max: 1
    target: ${{ inputs.skiasharp_pr }}
    replace-older-comments: true
    staged: ${{ github.ref != 'refs/heads/main' }}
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
pre-agent-steps:
  - name: Install report validation dependency
    run: >-
      python3 -m pip install --require-hashes --only-binary=:all:
      --requirement .agents/skills/review-skia-update/scripts/requirements.txt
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
evidence to write the review annotations; a trusted post-step validates them and
produces the report. Never approve, merge, or modify a PR.

## Post the review comment

After writing the annotations, call `add_comment` once with the review for the
companion SkiaSharp PR. The workflow fixes the target PR and replaces its
previous review comment, so do not pass a PR number or comment ID. Readers are
maintainers deciding whether to merge the sync, so lead with what they must look at.

Use this shape, with values from `raw-results.json` and your annotations:

```markdown
### Skia sync review: <riskAssessment> risk

Reviewed dotnet/skia `<meta.shas.prHead, first 10>` with SkiaSharp `<meta.shas.companionHead, first 10>`.

<2–5 sentences: what this sync changes and what the checks found.>

| Check | Result |
|---|---|
| Generated files | <generatedFiles.status> |
| Upstream integrity | <upstreamIntegrity.status> |
| Interop integrity | <interopIntegrity.status> |
| DEPS | <depsAudit.status> |
| Companion PR | <companionPr.status> |

<For checks that are not PASS: up to 5 bullets stating what the maintainer should verify or decide, and why.>

[Open the full review](https://dotnet.github.io/SkiaSharp/skia-sync/report.html?pr=<meta.skiaPrNumber>&skia=<meta.shas.prHead>&skiasharp=<meta.shas.companionHead>)
(it may take a minute to publish). Advisory only; this does not approve either PR.
```

Show statuses as `✅ Pass`, `🔍 Review required`, or `❌ Fail`, matching the
evidence exactly. The overall risk rating does not clear a flagged check.
When the companion findings are only the expected submodule pin and
`cgmanifest.json` hashes, ask the maintainer to confirm both match the reviewed
revisions. Describe the action once, in the follow-up bullets; do not say no
human review is needed while a check is flagged.

Use only the report link above; no other URLs, `@` mentions, or
`#123` references. Write plain prose: no HTML and no headings above `###`. Keep
the comment under 3,000 characters.
