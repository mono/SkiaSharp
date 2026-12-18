---
description: "Daily upstream Skia milestone sync - merges new commits, resolves conflicts, builds, tests, and creates PRs."

# -- Engine ------------------------------------------------------------
# Pin GPT-5.6 Sol for the primary update work so scheduled runs never fall back
# to a lower default model.
engine:
  id: copilot
  max-continuations: 3
model: gpt-5.6-sol

# Run title is fixed at dispatch, before the detector resolves anything, so it shows the
# requested inputs; the resolved target/branches are written to the run summary.
run-name: "Sync - Skia Upstream (${{ github.event.inputs.target || 'rotate' }} -> ${{ github.event.inputs.target_branch || 'auto' }})"

# -- Triggers ----------------------------------------------------------
# One fuzzy schedule every 6h. Scheduled runs pass no target, so the detector ROTATES:
# it picks ONE supported line from versions.json per run, round-robin
# (see .github/scripts/skia-sync-detect.sh / rotate_select). Manual dispatch may pin a
# specific `target` (a milestone number, or `main` for the upstream tip).
on:
  schedule: every 6h
  workflow_dispatch:
    inputs:
      target:
        description: "What to sync. Empty = rotate over the supported versions.json lines (the scheduled default). Or a milestone number (e.g. 151), or `main` for the very tip of upstream Skia (google/skia main HEAD — bleeding edge, NOT a version bump)."
        required: false
        type: string
      target_branch:
        description: "Optional dotnet/SkiaSharp base branch override. A release/<major>.<milestone>.x value must match the target milestone and selects that release line with its paired dotnet/skia release base. Empty uses normal main/release detection."
        required: false
        type: string

  # -- Pre-activation step -------------------------------------------
  # Runs BEFORE the agent job. Detects the target milestone + branch line.
  # All resolution and work-detection logic lives in the committed
  # .github/scripts/skia-sync-detect.sh (the single source of truth,
  # sparse-checked-out below).
  # Exit 1 = hard failure (explicit milestone input doesn't exist / branch missing).
  # skip=true output = nothing to sync; skip=false = verified work to do.
  # A missing output never activates the agent.
  # Outputs are available in the prompt via ${{ needs.pre_activation.outputs.* }}.
  steps:
    - name: Check out detection scripts
      uses: actions/checkout@v7.0.1
      with:
        sparse-checkout: .github/scripts
        persist-credentials: false
    - name: Detect milestone
      id: detect
      # Scheduled runs pass an empty target — the detector then ROTATES: it reads
      # versions.json's `support` block and picks one supported line per run, round-robin
      # by GITHUB_RUN_NUMBER (stable across jobs, so this gate and the agent-job prepare step
      # resolve the SAME target). Manual dispatch passes a milestone number or `main`.
      # Staged into an env var rather than interpolated into `run:`, so the free-form input
      # can't inject shell — the script consumes it as a real --target arg.
      env:
        SYNC_TARGET: ${{ github.event.inputs.target }}
        SYNC_BASE_BRANCH: ${{ github.event.inputs.target_branch }}
        GH_TOKEN: ${{ github.token }}
      run: |
        bash .github/scripts/skia-sync-detect.sh --output "$GITHUB_OUTPUT" --target "$SYNC_TARGET" --base-branch "$SYNC_BASE_BRANCH"
    - name: Summarize resolved sync
      if: always() && steps.detect.outcome == 'success'
      env:
        MODE: ${{ steps.detect.outputs.mode }}
        TARGET: ${{ steps.detect.outputs.target }}
        CURRENT: ${{ steps.detect.outputs.current }}
        BASE: ${{ steps.detect.outputs.base_branch }}
        SKIA_BASE: ${{ steps.detect.outputs.skia_base_branch }}
        SKIP: ${{ steps.detect.outputs.skip }}
      run: |
        {
          echo "### Skia sync: ${MODE} m${CURRENT} -> m${TARGET}"
          echo "- dotnet/SkiaSharp base: \`${BASE}\`"
          echo "- dotnet/skia base: \`${SKIA_BASE}\`"
          echo "- skip: ${SKIP}"
        } >>"$GITHUB_STEP_SUMMARY"

# -- Pre-activation outputs ------------------------------------------
# Expose detect step outputs for use in the prompt and other jobs.
# Required: without this, ${{ needs.pre_activation.outputs.target }} is empty.
jobs:
  activation:
    steps:
      - name: Archive trusted agent configuration
        # Keep modes and symlinks inside tar: Actions artifacts normalize loose
        # files to 0644. The runtime uploads /tmp/gh-aw/base after these steps.
        run: |
          mv /tmp/gh-aw/base /tmp/gh-aw/base-unpacked
          mkdir /tmp/gh-aw/base
          tar -cf /tmp/gh-aw/base/agent-config.tar -C /tmp/gh-aw/base-unpacked .
  pre-activation:
    outputs:
      current: ${{ steps.detect.outputs.current }}
      target: ${{ steps.detect.outputs.target }}
      upstream_ref: ${{ steps.detect.outputs.upstream_ref }}
      mode: ${{ steps.detect.outputs.mode }}
      skip: ${{ steps.detect.outputs.skip }}
      is_release: ${{ steps.detect.outputs.is_release }}
      base_branch: ${{ steps.detect.outputs.base_branch }}
      skia_base_branch: ${{ steps.detect.outputs.skia_base_branch }}
      head_branch: ${{ steps.detect.outputs.head_branch }}
  publish-sync:
    name: Publish original Skia and SkiaSharp history
    runs-on: ubuntu-latest
    needs: [agent, detection]
    if: >-
      needs.agent.result == 'success' &&
      needs.detection.result == 'success' &&
      needs.detection.outputs.detection_conclusion != 'failure'
    permissions:
      contents: read
      actions: write
    steps:
      - name: Check out trusted publishing scripts
        uses: actions/checkout@v7.0.1
        with:
          ref: ${{ github.sha }}
          fetch-depth: 0
          submodules: recursive
          persist-credentials: false
      - name: Download sync handoff
        uses: actions/download-artifact@v8.0.2
        with:
          name: skia-sync-publish
          path: ${{ runner.temp }}/skia-sync-publish
      - name: Restore validated sync branches
        env:
          SYNC_TARGET: ${{ github.event.inputs.target }}
          SYNC_BASE_BRANCH: ${{ github.event.inputs.target_branch }}
          GH_TOKEN: ${{ github.token }}
        run: |
          set -euo pipefail
          RESOLVED=$(mktemp)
          bash .github/scripts/skia-sync-detect.sh --resolve-only --output "$RESOLVED" --target "$SYNC_TARGET" --base-branch "$SYNC_BASE_BRANCH"
          # shellcheck disable=SC1090
          . "$RESOLVED"
          export EXPECTED_HEAD_BRANCH="$head_branch"
          export EXPECTED_BASE_BRANCH="$base_branch"
          export EXPECTED_SKIA_BASE_BRANCH="$skia_base_branch"
          python3 .github/scripts/skia-sync-publish-handoff.py restore "$RUNNER_TEMP/skia-sync-publish"
      - name: Push branches and create PRs
        id: publish
        env:
          GH_TOKEN: ${{ secrets.SKIASHARP_AUTOBUMP_TOKEN }}
        run: bash .github/scripts/skia-sync-push-prs.sh
      - name: Dispatch review for the published pair
        if: github.ref == 'refs/heads/main'
        env:
          GH_TOKEN: ${{ github.token }}
          SKIA_PR: ${{ steps.publish.outputs.skia_pr }}
          SKIASHARP_PR: ${{ steps.publish.outputs.skiasharp_pr }}
          SKIA_HEAD: ${{ steps.publish.outputs.skia_head }}
          SKIASHARP_HEAD: ${{ steps.publish.outputs.skiasharp_head }}
          MILESTONE: ${{ steps.publish.outputs.milestone }}
        run: |
          gh workflow run review-skia-sync.lock.yml --repo dotnet/SkiaSharp --ref main \
            -f "skia_pr=$SKIA_PR" -f "skiasharp_pr=$SKIASHARP_PR" \
            -f "skia_head=$SKIA_HEAD" -f "skiasharp_head=$SKIASHARP_HEAD" -f "milestone=$MILESTONE"
      - name: Dispatch merge messages for the published pair
        if: "!cancelled() && github.ref == 'refs/heads/main' && steps.publish.outcome == 'success'"
        env:
          GH_TOKEN: ${{ github.token }}
          SKIA_PR: ${{ steps.publish.outputs.skia_pr }}
          SKIASHARP_PR: ${{ steps.publish.outputs.skiasharp_pr }}
          SKIA_HEAD: ${{ steps.publish.outputs.skia_head }}
          SKIASHARP_HEAD: ${{ steps.publish.outputs.skiasharp_head }}
        run: |
          gh workflow run skia-sync-messages.lock.yml --repo dotnet/SkiaSharp --ref main \
            -f "skia_pr=$SKIA_PR" -f "skiasharp_pr=$SKIASHARP_PR" \
            -f "skia_head=$SKIA_HEAD" -f "skiasharp_head=$SKIASHARP_HEAD"

# -- Agent job gate --------------------------------------------------
# Only run the agent if pre-activation succeeded and explicitly found work to do.
if: needs.pre_activation.outputs.detect_result == 'success' && needs.pre_activation.outputs.skip == 'false'

# -- Checkout --------------------------------------------------------
checkout:
  - fetch-depth: 0
    submodules: recursive
timeout-minutes: 120
max-ai-credits: 2000
concurrency:
  group: skia-upstream-sync-${{ github.event.inputs.target_branch || 'auto' }}-${{ github.event.inputs.target || github.event.schedule || 'manual' }}
  cancel-in-progress: true
  job-discriminator: ${{ github.run_id }}

# -- Agent tools -----------------------------------------------------
tools:
  github:
    toolsets: [repos, pull_requests]
    allowed-repos: ["dotnet/skia", "dotnet/skiasharp"]
    min-integrity: none
  bash: ["*"]
  edit:

# -- Network allowlist -----------------------------------------------
# Skia build fetches deps from *.googlesource.com and GN from storage/cipd.
network:
  allowed:
    - defaults
    - github
    - dotnet
    - "chromium.googlesource.com"
    - "skia.googlesource.com"
    - "android.googlesource.com"
    - "dawn.googlesource.com"
    - "swiftshader.googlesource.com"
    - "chrome-infra-packages.appspot.com"
    - "gn.googlesource.com"
    - dart

# -- Environment -----------------------------------------------------
# Clang is required for the Linux native build (retpoline flag).
env:
  CC: clang
  CXX: clang++
  SKIA_SYNC_ARTIFACT_DIR: /tmp/gh-aw/agent
permissions:
  contents: read
  pull-requests: read

# -- Safe outputs ------------------------------------------------------
# No PR safe-output: it would flatten the native merge history into a patch.
# The ordinary publish-sync job pushes the exact commits from Git bundles.
safe-outputs:
  # report-as-issue defaults to true, but this workflow has no `issues: write` and a real sync
  # is NOT a no-op — disable the no-op→issue posting so genuine no-work runs don't try (and fail)
  # to file a "no-op runs" issue.
  noop:
    report-as-issue: false

# -- Sandbox -----------------------------------------------------------
# Mount host fontconfig config AND font files into the AWF chroot.
# /etc/fonts provides fonts.conf; /usr/share/fonts provides the actual .ttf files.
# Without BOTH, fontconfig resolves 0 fonts and SKTypeface tests fail (61 failures).
sandbox:
  agent:
    mounts:
      - "/etc/fonts:/etc/fonts:ro"
      - "/usr/share/fonts:/usr/share/fonts:ro"

# -- Pre-agent steps (host) ------------------------------------------
# Both steps: and pre-agent-steps: run on the HOST, not inside the AWF container.
# The agent runs in an AWF chroot. sandbox.agent.mounts handles /etc/fonts.
steps:
  - name: Extract trusted agent configuration
    # Runs after downloading activation, before the runtime restores trusted
    # config over the checkout. The archive came from activation's own snapshot.
    run: tar -xf /tmp/gh-aw/base/agent-config.tar -C /tmp/gh-aw/base
  - name: Set up agent output directory
    run: |
      mkdir -p /tmp/gh-aw/agent
  - name: Prepare Skia checkout
    # Same target resolution as the pre_activation detect step (see there). The agent job
    # can't read pre_activation's outputs (it only `needs:` activation), so re-run the
    # same committed detector to recover base_branch / skia_base_branch, then prepare the
    # submodule and exact upstream analysis range. For rotation runs (empty target), the
    # detector picks the SAME line as pre_activation because the round-robin index is
    # GITHUB_RUN_NUMBER (identical across jobs) and main's config is read at the immutable
    # $GITHUB_SHA. skia-sync-detect.sh is the single source of truth.
    env:
      SYNC_TARGET: ${{ github.event.inputs.target }}
      SYNC_BASE_BRANCH: ${{ github.event.inputs.target_branch }}
      GH_TOKEN: ${{ github.token }}
    run: |
      OUT=$(mktemp)
      bash .github/scripts/skia-sync-detect.sh --resolve-only --output "$OUT" --target "$SYNC_TARGET" --base-branch "$SYNC_BASE_BRANCH"
      set -a
      # shellcheck disable=SC1090
      . "$OUT"
      set +a
      bash .github/scripts/skia-sync-prepare-skia.sh
      {
        printf 'SKIA_SYNC_AUTOMATION=1\n'
        printf 'SKIA_SYNC_CURRENT=%s\n' "$current"
        printf 'SKIA_SYNC_TARGET=%s\n' "$target"
        printf 'SKIA_SYNC_UPSTREAM_REF=%s\n' "$upstream_ref"
        printf 'SKIA_SYNC_IS_RELEASE=%s\n' "$is_release"
        printf 'SKIA_SYNC_BASE_BRANCH=%s\n' "$base_branch"
        printf 'SKIA_SYNC_SKIA_BASE_BRANCH=%s\n' "$skia_base_branch"
        printf 'SKIA_SYNC_HEAD_BRANCH=%s\n' "$head_branch"
        printf 'SKIA_SYNC_PLATFORM=linux\n'
        printf 'SKIA_SYNC_ARCH=x64\n'
      } >> "$GITHUB_ENV"
  - name: Stage immutable workflow assets
    run: |
      RUNTIME_DIR="$RUNNER_TEMP/gh-aw/skia-sync-runtime"
      mkdir -p "$RUNTIME_DIR"
      cp -a .agents/skills/update-skia "$RUNTIME_DIR/update-skia"
      cp -a .github/scripts/skia-sync-push-prs.sh "$RUNTIME_DIR/skia-sync-push-prs.sh"
      cp -a .github/scripts/skia-sync-publish-handoff.py "$RUNTIME_DIR/skia-sync-publish-handoff.py"
      {
        printf 'SKIA_SYNC_RUNTIME_DIR=%s\n' "$RUNTIME_DIR"
        printf 'SKIA_SYNC_SKILL_DIR=%s\n' "$RUNTIME_DIR/update-skia"
      } >> "$GITHUB_ENV"
      chmod -R a-w "$RUNTIME_DIR"
  - name: Provision target .NET toolchain
    # eng/common/dotnet.sh installs the SDK pinned by the repository-root global.json, so
    # swap in the base commit's copy (resolved by skia-sync-prepare-skia.sh) and restore the
    # workflow's afterwards. Workloads use the same helper and pinned set as the base CI.
    run: |
      set -euo pipefail
      cp global.json "$RUNNER_TEMP/skia-sync-workflow-global.json"
      trap 'cp "$RUNNER_TEMP/skia-sync-workflow-global.json" global.json' EXIT
      cp "$SKIA_SYNC_DOTNET_GLOBAL_JSON" global.json

      export DOTNET_ROOT="$GITHUB_WORKSPACE/.dotnet"
      export DOTNET_INSTALL_DIR="$DOTNET_ROOT"
      export DOTNET_GLOBAL_INSTALL_DIR="$DOTNET_ROOT"
      export use_installed_dotnet_cli=false
      export PATH="$DOTNET_ROOT:$PATH"
      ./eng/common/dotnet.sh --version
      test "$("$DOTNET_ROOT/dotnet" --version)" = "$SKIA_SYNC_DOTNET_SDK"
      pwsh -NoLogo -NoProfile -File ./scripts/infra/managed/install-dotnet-workloads.ps1 \
        -SdkVersion "$SKIA_SYNC_DOTNET_SDK" -WorkloadSetVersion "$SKIA_SYNC_DOTNET_WORKLOAD" -Workloads android
      echo "Provisioned SDK $SKIA_SYNC_DOTNET_SDK with workload set $SKIA_SYNC_DOTNET_WORKLOAD"
      {
        echo "DOTNET_ROOT=$DOTNET_ROOT"
        echo "DOTNET_INSTALL_DIR=$DOTNET_INSTALL_DIR"
        echo "DOTNET_MULTILEVEL_LOOKUP=0"
      } >> "$GITHUB_ENV"
      echo "$DOTNET_ROOT" >> "$GITHUB_PATH"

# -- Pre-agent steps ---------------------------------------------------
# Run on the host before the agent starts. Packages installed here are visible
# in the AWF chroot (shared host filesystem), but dotnet tool restore does NOT
# carry into the chroot — the agent must run it itself.
pre-agent-steps:
  - name: Install native build dependencies
    # These run on the HOST and are visible to the agent's AWF chroot via the shared
    # filesystem. The agent itself CANNOT apt-install anything (no apt inside the chroot,
    # and the firewall blocks the Ubuntu archives), so every native build dependency must
    # be installed here.
    #
    # libc++: native/linux/build.cake builds libSkiaSharp/libHarfBuzzSharp with
    # `-stdlib=libc++` (clang's LLVM C++ runtime). On the real CI this comes from the
    # .NET cross-compilation image; for this host build we must install libc++-dev +
    # libc++abi-dev or the compile fails with "cannot find <libc++ headers>". Keep this in
    # sync with native/linux/build.cake's extra_cflags/extra_ldflags.
    run: |
      sudo apt-get update -qq
      sudo apt-get install -y clang libc++-dev libc++abi-dev fontconfig libfontconfig1-dev ninja-build fonts-dejavu-core ttf-ancient-fonts xvfb mesa-utils libgl1-mesa-dri libglx-mesa0 mesa-vulkan-drivers vulkan-tools
      LAVAPIPE_ICD=$(dpkg -L mesa-vulkan-drivers | grep -E '/lvp_icd(\.x86_64)?\.json$' | head -n 1)
      if [ -z "$LAVAPIPE_ICD" ]; then
        echo "::error::No matching lavapipe ICD manifest was found in the installed mesa-vulkan-drivers package files."
        exit 1
      fi
      export VK_ICD_FILENAMES="$LAVAPIPE_ICD"
      export VK_DRIVER_FILES="$LAVAPIPE_ICD"
      {
        echo "VK_ICD_FILENAMES=$LAVAPIPE_ICD"
        echo "VK_DRIVER_FILES=$LAVAPIPE_ICD"
      } >> "$GITHUB_ENV"
      fc-cache -f
    env:
      DEBIAN_FRONTEND: noninteractive
  - name: Verify Mesa lavapipe
    run: |
      set -euo pipefail
      if [ ! -r "$VK_DRIVER_FILES" ]; then
        echo "::error::Mesa lavapipe ICD manifest is missing or unreadable: $VK_DRIVER_FILES"
        exit 1
      fi

      VULKANINFO_OUTPUT=$(mktemp)
      if ! vulkaninfo --summary >"$VULKANINFO_OUTPUT" 2>&1; then
        cat "$VULKANINFO_OUTPUT"
        echo "::error::vulkaninfo could not initialize the pinned Mesa lavapipe ICD."
        exit 1
      fi
      cat "$VULKANINFO_OUTPUT"

      if ! grep -Eiq '(deviceName|driverName).*(llvmpipe|lavapipe)' "$VULKANINFO_OUTPUT"; then
        echo "::error::The pinned Vulkan ICD did not expose Mesa lavapipe/llvmpipe."
        exit 1
      fi
      echo "Verified deterministic software Vulkan through $VK_DRIVER_FILES"
  - name: Verify Mesa software OpenGL
    run: |
      set -euo pipefail
      nohup Xvfb :99 -screen 0 1280x1024x24 > /tmp/xvfb.log 2>&1 &
      sleep 3
      {
        echo "DISPLAY=:99"
        echo "LIBGL_ALWAYS_SOFTWARE=1"
        echo "GALLIUM_DRIVER=softpipe"
      } >> "$GITHUB_ENV"

      DISPLAY=:99 LIBGL_ALWAYS_SOFTWARE=1 GALLIUM_DRIVER=softpipe \
        glxinfo -B | tee /tmp/glxinfo.txt
      if ! grep -Eiq 'renderer string:.*softpipe' /tmp/glxinfo.txt; then
        cat /tmp/xvfb.log
        echo "::error::Mesa software OpenGL did not initialize with softpipe."
        exit 1
      fi
      echo "Verified deterministic software OpenGL through Mesa softpipe on Xvfb."
# -- Post-agent steps -----------------------------------------------
# Run AFTER the AI finishes. Finalize and package local commits without credentials.
post-steps:
  - name: Finalize sync metadata
    env:
      SKIA_SYNC_RUNTIME_DIR: ${{ runner.temp }}/gh-aw/skia-sync-runtime
    run: |
      set -euo pipefail
      test "$(git branch --show-current)" = "$SKIA_SYNC_HEAD_BRANCH"
      test "$(git -C externals/skia branch --show-current)" = "$SKIA_SYNC_HEAD_BRANCH"

      UNEXPECTED_CHANGES=$(
        {
          git diff --name-only
          git diff --cached --name-only
        } | sort -u | grep -Ev '^(cgmanifest\.json|scripts/VERSIONS\.txt|scripts/azure-templates-variables\.yml|externals/skia)$' || true
      )
      if [ -n "$UNEXPECTED_CHANGES" ]; then
        echo "::error::The agent left uncommitted semantic changes:"
        echo "$UNEXPECTED_CHANGES"
        exit 1
      fi

      python3 "$SKIA_SYNC_SKILL_DIR/scripts/update_versions.py" --repo-root "$GITHUB_WORKSPACE"

      if ! git -C externals/skia diff --quiet || ! git -C externals/skia diff --cached --quiet; then
        echo "::error::The finalizer changed dotnet/skia; the agent did not commit its native work."
        exit 1
      fi

      git add cgmanifest.json scripts/VERSIONS.txt scripts/azure-templates-variables.yml externals/skia
      if ! git diff --cached --quiet; then
        git config user.name "SkiaSharp Sync"
        git config user.email "devnull@localhost"
        git commit -m "[skia-sync] Finalize deterministic metadata"
      fi
      git diff --quiet
      git diff --cached --quiet

      # The agent must never edit the target toolchain to fit its environment. SDK and CI
      # workload pins fail the run; project/MSBuild files may legitimately change for an
      # upstream adaptation, so those are flagged for human review instead.
      TOOLCHAIN_CHANGES=$(
        {
          git diff --name-only "$SKIA_SYNC_PARENT_BASE_SHA" HEAD -- '*global.json'
          if git diff "$SKIA_SYNC_PARENT_BASE_SHA" HEAD -- scripts/azure-templates-variables.yml |
              grep -Eq '^[-+][[:space:]]+DOTNET_'; then
            echo "scripts/azure-templates-variables.yml (DOTNET_* variables)"
          fi
        } | sort -u
      )
      PROJECT_CHANGES=$(
        git diff --name-only "$SKIA_SYNC_PARENT_BASE_SHA" HEAD -- '*.props' '*.targets' '*.csproj' | sort -u
      )
      if [ -n "$PROJECT_CHANGES" ]; then
        echo "::warning::The sync changed MSBuild or project files; flagged for human review:"
        echo "$PROJECT_CHANGES"
        {
          printf '\n## Toolchain review\n\n'
          printf 'This sync changed MSBuild or project files. Confirm each is a genuine '
          printf 'upstream adaptation, not a workaround for the agent environment:\n\n'
          while IFS= read -r path; do printf -- '- %s\n' "$path"; done <<<"$PROJECT_CHANGES"
        } >> "$SKIA_SYNC_ARTIFACT_DIR/skia-sync-skiasharp-summary.md"
      fi
      if [ -n "$TOOLCHAIN_CHANGES" ]; then
        echo "::error::The sync changed the target SDK or workload pins; report toolchain mismatches as provisioning failures:"
        echo "$TOOLCHAIN_CHANGES"
        exit 1
      fi
  - name: Package sync branches and validation reports
    run: python3 "$SKIA_SYNC_RUNTIME_DIR/skia-sync-publish-handoff.py" pack "$RUNNER_TEMP/skia-sync-publish"
  - name: Upload sync handoff
    uses: actions/upload-artifact@v7.0.2
    with:
      name: skia-sync-publish
      path: ${{ runner.temp }}/skia-sync-publish
      if-no-files-found: error
      retention-days: 7
---

# Sync - Skia Upstream

Read `$SKIA_SYNC_SKILL_DIR/SKILL.md` and use that immutable staged copy as the complete
engineering process. Load one numbered phase reference at a time from the same directory.

## 1. Resolved runtime state

| Value | Resolved setting |
|---|---|
| Current milestone | `${{ needs.pre_activation.outputs.current }}` |
| Target milestone | `${{ needs.pre_activation.outputs.target }}` |
| Upstream ref | `${{ needs.pre_activation.outputs.upstream_ref }}` |
| Parent base | `${{ needs.pre_activation.outputs.base_branch }}` |
| dotnet/skia base | `${{ needs.pre_activation.outputs.skia_base_branch }}` |
| Shared head branch | `${{ needs.pre_activation.outputs.head_branch }}` |
| Release-line mode | `${{ needs.pre_activation.outputs.is_release }}` |
| Build target | `linux / x64` |

These values are exported as `SKIA_SYNC_*`. Phase 01 target resolution and no-work detection are
already complete; verify the supplied refs and begin its research work. Do not re-derive or replace
the supplied values.

## 2. Provisioned environment

- The selected parent base is fetched, the submodule is aligned to that base's exact recorded
  pointer, and the target upstream ref and recorded base-upstream SHA are fetched.
- The exact update-skia skill from the triggering workflow revision is staged read-only at
  `$SKIA_SYNC_SKILL_DIR`. It remains authoritative after the product checkout switches branches.
- The .NET SDK (`global.json`) and Android workload set (`DOTNET_WORKLOAD_VERSION`) of the
  resolved base commit are installed in `.dotnet` with `eng/common/dotnet.sh` and CI's
  `install-dotnet-workloads.ps1`, and exported through `PATH` / `DOTNET_ROOT`.
- No native tree is prebuilt. The first mandatory merged-target source build starts cold and normally
  takes 10–20 minutes. Wait for it to finish; do not treat the expected quiet compile period as a hang,
  cancel it, or restart it solely because of its duration.
- Clang, libc++, fontconfig/fonts, Ninja, Android workload, Xvfb, and Mesa software GL/Vulkan are
  installed. Mesa softpipe and the lavapipe ICD are pinned so every Linux backend required by
  `GpuPolicy` executes deterministically.
- The sandbox cannot install host packages. Diagnose update failures in source, dependencies, or
  durable repository configuration; do not alter flags to mask a missing prerequisite.

## 3. Execution contract

- Complete Phases 02–10 in order. Phase 03 must finish before either feature branch is created.
- The agent job starts only after upstream work is detected. It must complete or fail; never return
  `noop` or human-review output for an unresolved build/test failure.
- Build and test failures are work to diagnose and fix. The final gate is the unfiltered solution
  with every maintained host and every `GpuPolicy`-required backend executing successfully, exactly
  as defined by the skill.
- For a deterministic failure, trace the failing call through its direct implementation and
  preconditions before widening the search. Expand to surrounding logs or broader history only when
  evidence rules out that path.
- Commit only to `${{ needs.pre_activation.outputs.head_branch }}` in both local repositories.
- Never modify `global.json`, SDK/TFM/workload properties, or project target frameworks to work
  around the agent environment, and never enable `UsePreviewTFM`. Report a toolchain mismatch
  as a provisioning failure. The host fails the run on committed `global.json` or CI `DOTNET_*`
  changes and flags committed props, targets, or project file changes for human review.

## 4. Automated delivery

After every gate passes, follow Phase 11's **Automated delivery** contract. Do not push branches or
create real PRs/issues from the agent. Write the required artifacts directly in
`$SKIA_SYNC_ARTIFACT_DIR` (`/tmp/gh-aw/agent`), not in a subdirectory: initialize
`ARTIFACT_DIR` with the skill's snippet and never assign it a hardcoded path. The host
rejects the handoff when `skia-sync-skia-summary.md` or `skia-sync-skiasharp-summary.md`
is missing from that exact directory. Then call `noop` once to report that local validation is complete
and publication is delegated to the host. This is a status signal only, not a claim
that there was no engineering work or that PRs already exist.
The host packages both committed branches and validation reports. The ordinary publishing
job verifies the handoff against the resolved branch names, pushes the exact original
commits, and creates the two cross-linked draft PRs using the workflow revision's scripts.
Never use a PR safe-output or flatten the native merge into a patch.
