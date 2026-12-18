# 06–07 — Update and native build

## Phase 06 — update version surfaces

After Phase 02/03's source-backed version comparison and Phase 05's dependency decisions pass,
hydrate merged `DEPS` to verify the selected versions. Do not defer downgrade detection until
hydration or the manifest gate:

```bash
python3 externals/skia/tools/git-sync-deps
```

This synchronizes dependency source only; it does not build native binaries. Then run the
maintained version helper from the parent repository. The explicit arguments below support local
runs using Phase 01's resolved values; automation reads those values directly from `SKIA_SYNC_*`:

```bash
python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/update_versions.py" \
  --repo-root "${GITHUB_WORKSPACE:-$PWD}" --artifact-dir "$ARTIFACT_DIR" \
  --current "$SKIA_SYNC_CURRENT" --target "$SKIA_SYNC_TARGET" \
  --upstream-ref "$SKIA_SYNC_UPSTREAM_REF" \
  --upstream-sha "$SKIA_SYNC_TARGET_UPSTREAM_SHA" \
  --parent-base-sha "$SKIA_SYNC_PARENT_BASE_SHA" \
  --parent-skia-sha "$SKIA_SYNC_PARENT_SKIA_SHA"
```

The helper updates and validates `scripts/VERSIONS.txt`, the Skia registrations in
`cgmanifest.json`, `scripts/azure-templates-variables.yml`, and the native C API version. Native
artifact tests read SONAME expectations directly from `VERSIONS.txt`; no separate map needs updating.
The helper reads the workflow-resolved `SKIA_SYNC_*` values in automation and implements all modes:

- Milestone bump: advance milestone and package/native versions.
- Same-milestone bug-fix: keep versions and advance Skia hashes.
- Upstream `main`: keep versions and advance the submodule/hash while still checking APIs.

Before changing metadata, it verifies that `include/core/SkMilestone.h` matches the retained or
target managed milestone. A mismatch is a required, evidence-backed fork adaptation to commit
before the native build, not an expected build failure.

It also compares the parent gitlink (`SKIA_SYNC_PARENT_SKIA_SHA`) and working-tree `DEPS`, writes
`$ARTIFACT_DIR/skia-dependency-changes.json`, and mechanically synchronizes each tracked
registration's `skia_dependency.revision` while recording old/new URLs and SHAs in the artifact.
A changed tracked dependency intentionally
causes the helper to fail until you:

1. Read the checked-out dependency's authoritative version constant, header, CMake project,
   changelog, README, or tag.
2. Update `component.other.version` when needed.
3. Set `skia_dependency.version_reviewed_identity` to the final DEPS `URL@revision`.
4. Set `skia_dependency.version_source` to the exact source and value inspected.
5. Update the corresponding `skia-dependency-decisions.md` row.
6. Rerun the helper and require its gate to pass.

A revision-only roll may retain the same semantic version, but still requires the final reviewed
identity and source evidence. The helper rejects a manifest version bump when that dependency's
DEPS identity did not change. It is idempotent; rerun it after every final DEPS/native adaptation
and after the final dotnet/skia fix commit so the parent records the exact tested state.
Every tracked registration, including an unchanged legacy entry, must have non-empty
`version_source` evidence. Backfill missing `skia_dependency` evidence from the hydrated source so
supported branches become compliant over time without changing semantic versions unnecessarily.
The script proves identity coverage and rejects missing source evidence. The parent agent reads each
cited source, and the final summaries list every tracked semantic-version decision for human review.

## Phase 07 — build the updated native source

Never use `externals-download` during a Skia update. Run `build_native.py` with the resolved
platform and architecture; it restores tools and builds from source. Example targets:

| Host | Command |
|---|---|
| Linux x64 | `python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/build_native.py" --repo-root "${GITHUB_WORKSPACE:-$PWD}" --platform linux --arch x64 --artifact-dir "$ARTIFACT_DIR"` |
| Linux arm64 | `python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/build_native.py" --repo-root "${GITHUB_WORKSPACE:-$PWD}" --platform linux --arch arm64 --artifact-dir "$ARTIFACT_DIR"` |
| Windows x64 | `python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/build_native.py" --repo-root "${GITHUB_WORKSPACE:-$PWD}" --platform windows --arch x64 --artifact-dir "$ARTIFACT_DIR"` |
| macOS arm64 | `python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/build_native.py" --repo-root "${GITHUB_WORKSPACE:-$PWD}" --platform macos --arch arm64 --artifact-dir "$ARTIFACT_DIR"` |
| macOS x64 | `python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/build_native.py" --repo-root "${GITHUB_WORKSPACE:-$PWD}" --platform macos --arch x64 --artifact-dir "$ARTIFACT_DIR"` |

```bash
set -euo pipefail
python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/build_native.py" \
  --repo-root "${GITHUB_WORKSPACE:-$PWD}" --artifact-dir "$ARTIFACT_DIR" \
  --platform "{PLATFORM}" --arch "{ARCH}"
```

Require exit 0 before continuing. Inspect `native-build.log` for failures; prior attempts remain
in `native-build-attempt-*.log`.

Run the helper as one foreground shell invocation and wait for that invocation to return. Do not
wrap it in `nohup`, append `&`, or start progress-polling commands; the shell tool can remain active
for the full build.

Automation may provide a built/cached base tree so GN, Ninja, and unchanged dependencies can be
reused. That is only an optimization; the merged-target source build remains mandatory.

### Evidence-driven build loop

Treat each distinct failure as a new gate:

1. Capture the first real compiler/linker/GN/dependency error.
2. Trace it to target source, fork customization, dependency state, or durable build configuration.
3. Make one coherent fix for that cause.
4. Rebuild and prove that failure is gone before investigating a different one.
5. If the exact failure repeats, prove the changed code/configuration was actually compiled.

| Failure class | Investigation direction |
|---|---|
| Missing or renamed C++ API | Adapt the C API include/call/type to target source |
| Struct/static assert | Reconcile C representation and managed mapping |
| Missing dependency API/source | Reopen the dependency decision and hydrated revision |
| Obsolete GN arg | Update durable `native/**/build.cake` configuration |
| Newly optional module | Follow existing fork policy; otherwise add its supported dependency or report the product decision |
| Undefined symbol | Check feature guards, defines, and explicit target dependencies |

Read only the matching build/C API section of
[../known-gotchas.md](../known-gotchas.md). Do not add a one-off `--gnArgs` value or alter
compiler/linker flags merely to silence one host. A genuinely required GN choice belongs in every
affected platform's `native/**/build.cake` and must be reported for cross-platform review.

When evidence disproves an earlier dependency or risk conclusion, update
`skia-dependency-decisions.md` and `skia-breaking-change-analysis.md` by replacing the provisional
entry, and record the later finding and resolution in `skia-validation-followup.md`. Never rewrite
the independent `skia-validation-review.md`. Commit each proven post-merge dependency/C API
adaptation in dotnet/skia as a separate explanatory commit.

After every dotnet/skia adaptation, rerun `audit_fork_patches.py` with the Phase 05 arguments. Fill
new or changed rows and require `--validate` to pass again. Reuse the exact Phase 05
`python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/audit_fork_patches.py"`
command rather than searching for another copy of the helper. Once it passes for an unchanged set
of input SHAs and decisions, do not immediately rerun it.

Before Phase 08, rerun `update_versions.py` against final `DEPS`, then reconcile every row in
`skia-dependency-changes.json` with the main decision table and the built source. Rewrite affected
rows and delete superseded provisional text; do not leave contradictory
preserve/accept/compatibility conclusions. The helper must pass with no unverified tracked
dependency.

## Gate

- Version helper passes for the selected mode.
- Updated target native library builds from source.
- Every build failure is resolved rather than bypassed.
- Dependency and analysis artifacts match the built tree.
- `update_versions.py` passes: every tracked changed dependency has source-backed semantic-version
  evidence, and no unrelated Component Governance version changed.
- The refreshed fork-patch audit validates.
