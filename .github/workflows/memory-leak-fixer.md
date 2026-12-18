---
# =============================================================================
# Fixer - Memory Leak
#
# Periodic AI-driven workflow that SCANS the repo's managed C# for a native
# ownership / disposal memory leak, PROVES it with a red→green regression test,
# FIXES it, and opens a DRAFT PR. Adapted from dotnet/maui's leak scanner+fixer
# idea to our real leak focus areas (undisposed SKObject handles, wrong
# `owns:` flags, same-instance double-dispose, unremoved view/handler
# subscriptions, `fixed`-pointer lifetime). Scope: managed C# only — the native
# Skia under externals/skia/** is upstream and out of scope.
#
# All the domain knowledge lives in the reusable skill
# `.agents/skills/memory-leak-fixer/SKILL.md`; this file is the schedule + the
# guardrails (one finding per run, de-dup, validate-before-PR).
# =============================================================================
description: "Scan the repo's managed C# for a native ownership/disposal memory leak, prove it with a red→green test, fix it, and open a draft PR."

environment: gh-aw-agents

# -- Engine ------------------------------------------------------------
# Leak reasoning (ownership tracing + a correct minimal fix) is hard and
# needs strong coding, while the mandatory red-to-green proof makes Terra the
# best cost/capability tradeoff for this twice-daily workflow.
model: gpt-5.6-terra
engine:
  id: copilot
# -- Triggers ----------------------------------------------------------
# Every 12h + manual + PR-driven self-test. Every run does the same full
# scan→prove→fix→file pipeline; the knobs are `dry_run` (do everything but open
# nothing) and `focus_area` (force one leak focus area instead of the time-based
# rotation — for testing a specific focus area on demand). A `pull_request` that edits THIS workflow or its skill re-runs
# the whole pipeline in FORCED DRY-RUN (see Step 2.6) so we can iterate on the
# prompt/skill and watch the run without ever opening a real PR/issue.
on:
  schedule: every 12h
  workflow_dispatch:
    inputs:
      dry_run:
        description: "Do the full scan→prove→fix locally but do NOT open a PR/issue."
        required: false
        default: false
        type: boolean
      focus_area:
        description: "Force a specific leak focus area 0-10 (see the skill's per-focus references) instead of the time-based round-robin. Leave blank to rotate."
        required: false
        default: ""
        type: string
  pull_request:
    paths:
      - ".github/workflows/memory-leak-fixer.md"
      - ".github/workflows/memory-leak-fixer.lock.yml"
      - ".agents/skills/memory-leak-fixer/**"

# Only ever run on the canonical repo — never on forks.
if: |
  github.repository == 'dotnet/SkiaSharp'

# Give the skill's Phase 5 report a writable step-summary sink (mirrors the
# convention used by auto-triage).
steps:
  - name: Prepare sandbox .NET runtime directory
    run: |
      mkdir -p /tmp/gh-aw
      RUNTIME_DIR=$(mktemp -d /tmp/gh-aw/dotnet-runtime.XXXXXX)
      chmod 700 "$RUNTIME_DIR"
      printf 'XDG_RUNTIME_DIR=%s\n' "$RUNTIME_DIR" >> "$GITHUB_ENV"
  - name: Redirect step summary into agent-writable directory
    run: |
      mkdir -p /tmp/gh-aw/agent
      touch /tmp/gh-aw/agent/step-summary.md
      rm -f /tmp/gh-aw/agent-step-summary.md
      ln -s /tmp/gh-aw/agent/step-summary.md /tmp/gh-aw/agent-step-summary.md

concurrency:
  group: "memory-leak-fixer"
  cancel-in-progress: false
  job-discriminator: ${{ github.run_id }}

timeout-minutes: 120

# create-pull-request is commit-based and needs full history for its branch ops
# (and for the skill's git-commit-count focus rotation). This skill is managed-C#
# only and builds against pre-built natives (externals-download), so the skia
# source submodule is NOT needed — a plain checkout keeps runs fast.
checkout:
  - fetch-depth: 0

permissions:
  contents: read
  issues: read
  pull-requests: read

# -- Agent tools -----------------------------------------------------
# The agent reads source, writes a throwaway probe + a regression test, edits
# managed C# to fix, builds, tests, then commits. `dotnet`/`pwsh`/`git` are the
# work tools; `gh` powers de-dup queries. No `sed`/`awk` in-place edits — use the
# edit tool so changes are reviewable.
tools:
  github:
    toolsets: [issues, pull_requests, search]
    allowed-repos: ["dotnet/skiasharp"]
    min-integrity: none
  edit:
  bash: ["dotnet", "pwsh", "git", "gh", "find", "ls", "cat", "grep", "head", "tail", "wc", "jq", "tee", "sed", "awk", "tr", "cut", "sort", "uniq", "xargs", "echo", "date", "mkdir", "test", "env", "basename", "dirname", "bash", "sh", "chmod", "cp", "mv", "rm"]

# -- Network allowlist -----------------------------------------------
# nuget.org for the shipped-package leak probe; the SkiaSharp-CI Azure DevOps
# feed + blob storage for `externals-download` pre-built natives; the `dotnet`
# ecosystem covers pkgs.dev.azure.com and the SDK/restore hosts.
network:
  allowed:
    - defaults
    - github
    - dotnet
    - "*.blob.core.windows.net"

# -- Safe outputs ------------------------------------------------------
# A confirmed, managed-C#-fixable leak emits a PAIR: a [memory-leak] issue (the
# finding) + a draft fix PR that closes it on merge (Fixes #<temp-id>, resolved
# by gh-aw to the real number). When the only correct fix is native / upstream
# Skia (out of scope here), the issue is filed alone. Quiet/dry runs emit a noop.
#
# Labels: a memory leak is a performance concern, so both the issue and the PR
# carry `tenet/performance` (the quality-tenet umbrella) + `perf/memory-leak`
# (the performance sub-type). See the perf/* taxonomy in the issue-triage skill
# (.agents/skills/issue-triage/references/labels.md).
safe-outputs:
  # Structurally force preview mode for PR self-tests and explicit dry runs so
  # model noncompliance cannot create GitHub resources.
  staged: ${{ github.event_name == 'pull_request' || (github.event_name == 'workflow_dispatch' && inputs.dry_run) }}
  create-pull-request:
    title-prefix: "[memory-leak] "
    labels: [tenet/performance, perf/memory-leak, partner/agentic-workflows]
    draft: true
    allowed-base-branches: [main]
  create-issue:
    title-prefix: "[memory-leak] "
    labels: [tenet/performance, perf/memory-leak, partner/agentic-workflows]
    allowed-labels: [tenet/performance, perf/memory-leak, partner/agentic-workflows]
    max: 1
  noop:
    report-as-issue: false
imports:
  - shared/aw-data.md
---

# Fixer - Memory Leak

You **scan** the repo's **managed C#** for one native ownership / disposal memory leak,
**prove** it with a red→green regression test, **fix** it, then **file the finding as a
`[memory-leak]` issue and open a draft PR that closes it** (`Fixes #…`) — or, when the only
correct fix is in native / upstream Skia (out of scope here), file the `[memory-leak]` issue
alone. **One finding per run.**

**Read this first — set your expectations correctly:**

- This codebase is **mature and heavily-hardened**. There is **no planted/seeded/injected
  bug** to find. Most runs will (and should) find **nothing convincing** — that is the normal,
  expected, successful outcome, **not** a failure and **not** a puzzle with a guaranteed answer.
  Do **not** invent a leak, do **not** rationalize well-documented, deliberately-hardened code
  as "decoys," and do **not** lower your evidence bar just to produce a result.
- A quiet run is a **first-class success**: when you find nothing that clears the bar, emit
  exactly **one `noop`** safe output summarizing what you scanned and why nothing qualified.
  A `noop` is the correct "nothing to do" signal — silence makes the run look incomplete.
- **Scope is managed C# only.** Fix only code the repo owns — `binding/**` and `source/**`.
  Everything under `externals/skia/**` (including our C shim) is upstream Skia: not checked
  out, not buildable here (native tests use pre-built packages via `externals-download`), and
  out of scope. A leak whose only correct fix is native is **issue-only** (see 2.4).
- **Timebox the scan.** Do one focused pass over the leak focus areas, pick the single strongest
  candidate early, and stop. If nothing clears the bar in that pass, emit the `noop` and finish
  — do not launch open-ended sub-agent explorations that may not return within the budget.

All the methodology lives in the skill. Follow it exactly.

## Step 1 — Run the memory-leak-fixer skill

First run `dotnet tool list --local` inside the agent sandbox to verify .NET
startup and its runtime-directory access, even if the scan later finds no candidate.
This only lists tool declarations; it does not restore tools or download natives.
If it fails, report the infrastructure failure with `report_incomplete` and stop.

Read and follow `.agents/skills/memory-leak-fixer/SKILL.md` end-to-end.

**Every run does the same thing — "Scan and fix"** (skill Phase 1 → 2 → 3 → 4 → 5): hunt a new
leak, prove it, fix it, then file the finding issue + linked fix PR. There is no per-issue target
mode. The only variation is dry-run — forced on `pull_request`, opt-in via the `dry_run` input
(see Guardrail 6).

**Focus area override:** `${{ github.event.inputs.focus_area }}` — if that shows a bare
number **0–10**, pass it to the skill's Phase 1.1 as the focus area and **skip the round-robin**
computation. If it is blank (schedule / PR / dispatch without the input), use the normal
time-based round-robin. This is only a testing knob to target a specific focus area on demand; it
changes nothing else about the run.

Keep scratch work (such as the `/tmp/gh-aw/agent/leakprobe` project) under `/tmp/gh-aw/agent/`.
Before finishing, always write `/tmp/gh-aw/outputs/leak-fixer/notes.md` (focus area, candidates,
probe results, outcome) and copy any probe logs there as `.log` files — not build outputs. The
host publishes `/tmp/gh-aw/outputs/` as the run's `aw-data` artifact and fails if it is empty.
Each bash call is a fresh subshell — re-`cd` as needed.

## Step 2 — Guardrails (in addition to the skill's golden rules)

1. **What to emit — one finding per run.** For a confirmed, managed-C#-fixable leak, emit the
   **linked pair**: one `create-issue` (the finding, with a `temporary_id`) **and** one
   `create-pull-request` (the fix, whose body ends with `Fixes #<that temporary_id>` so merging
   auto-closes the issue) — see skill Phase 4. If the only correct fix is native / upstream (out
   of scope) → emit the **`create-issue` alone**. If nothing clears the bar → exactly one
   **`noop`**. Never finish a run with no safe output at all (that makes the run look incomplete).
2. **Cheap discovery and de-dup before bootstrap.** Complete the focused source scan and skill
   Phase 1.3 before any local-tool restore or native download; skip any candidate already covered
   by an OPEN `[memory-leak]` issue or PR on `dotnet/SkiaSharp`. A candidate whose only prior item is
   CLOSED may be re-filed. Only after one managed-C# candidate has a citable ownership path and
   clears de-dup, run `dotnet tool restore && dotnet cake --target=externals-download` exactly
   once. This remains mandatory before any source build or test, but a quiet/duplicate run must
   not run it and later phases must not repeat it.
3. **Validate before you open a PR.** Only open a PR when you have demonstrated the
   regression test **fails without the fix and passes with it** (skill Phase 3, both
   directions). No red→green ⇒ no PR.
4. **Managed-C# fixes only.** The fix must live in `binding/**` / `source/**`, use the single
   post-qualification `externals-download` bootstrap from Guardrail 2, and be validated with
   `dotnet test`. If the strongest candidate's only correct fix is in native / upstream Skia
   (`externals/skia/**`, including the C shim), do **not** open an unvalidated PR — file a
   `[memory-leak]` issue with the Phase 1–2 evidence and the proposed fix instead.
5. **Never weaken, skip, mute, or delete a test, and never edit `*.generated.cs` or anything
   under `externals/skia/**`** (upstream Skia + the C shim are out of scope for this skill).
6. **Dry run (forced on PRs).** Decide from the trigger `${{ github.event_name }}`:
   `pull_request` → **always DRY-RUN** (a PR editing this workflow/skill is a self-test);
   `workflow_dispatch` with the **dry_run** input `true` (shown as
   `${{ github.event.inputs.dry_run }}`) → **DRY-RUN**; `schedule` → real run. In DRY-RUN you do the
   full scan→prove→fix locally but you **MUST NOT** emit any `create-pull-request` or
   `create-issue` safe output under any circumstances. Instead, report your findings in the
   step summary **and** emit exactly one **`noop`** whose body is that same summary (what you
   scanned, the strongest candidate if any, and — had this been a real run — the finding you
   would have filed and the fix PR you would have opened). Never finish a dry run with no safe output.
7. **AI attribution.** Every PR/issue body must clearly state it was produced by this
   agentic workflow + the `memory-leak-fixer` skill, and include an honest scope note
   (framework bug vs footgun; empirically-proven vs statically-reasoned; ABI impact).
8. **Report only checked scope.** A summary may call a scan exhaustive only after inspecting every
   result from a named, bounded, untruncated query/path. Otherwise say it was representative and
   name the files/candidates actually opened. The skill maps each focus area to one self-contained
   reference file; read that selected file, and do not imply that its historical examples are
   source sites inspected in this run.

## Step 3 — Report

Append a short summary to `/tmp/gh-aw/agent/step-summary.md` (this file is symlinked to the
run's step summary — do **not** use `$GITHUB_STEP_SUMMARY`): the leak focus area, the candidate
(with `file:line`), the proof result (alive/collected counts or red→green status), the exact
checked query/path and files/candidates opened, and the resulting issue + PR links — or "no
convincing candidate this run" for a quiet run.

Then make sure you have emitted the safe output(s) from Step 2.1: the **issue + PR pair** (or a
`create-issue` alone when the fix is out of scope), or — for a dry run or a quiet run — a single
`noop` carrying this same summary. Never finish the run with no safe output.