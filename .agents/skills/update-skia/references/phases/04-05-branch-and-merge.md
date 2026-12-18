# 04–05 — Branch and merge

Require the Phase 03 analysis, dependency-decision, and review artifacts before using this file.
Read only `DEPS: Fork-Customized Dependencies`, `Genuine Merge Required`,
`Conflict Resolution by File Category`, and `Verify-Upstream-or-Reapply` in
[../known-gotchas.md](../known-gotchas.md).

## Phase 04 — create matched feature branches

Use the deterministic branch helper for a new update. It consumes the exact parent and Skia SHAs
resolved in Phase 01; do not replace them with current branch tips or reproduce its Git operations
manually.

```bash
python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/prepare_branches.py" \
  --repo-root "${GITHUB_WORKSPACE:-$PWD}"
```

The helper fails instead of resetting existing branches or dirty files. On success:

- the parent feature branch starts at `{PARENT_BASE_SHA}`;
- every recursive submodule matches that parent commit;
- the submodule pointer equals `{PARENT_SKIA_SHA}`, which must be an ancestor of `{SKIA_BASE_SHA}`
  (the `origin/{SKIA_BASE_BRANCH}` tip); and
- the dotnet/skia feature branch is created from `{SKIA_BASE_SHA}`, so already-merged native history is
  preserved even when the parent gitlink lags.

If either feature branch already exists, stop and inspect its base and commits. Reuse it only when
it is the intended continuation; never reset or overwrite unrelated work.

## Phase 05 — genuine upstream merge

### Snapshot the fork before merging

```bash
cd externals/skia
MB=$(git merge-base "origin/{SKIA_BASE_BRANCH}" "upstream/{UPSTREAM_REF}")
git log --oneline "$MB..origin/{SKIA_BASE_BRANCH}" \
  > "$ARTIFACT_DIR/fork-patches-before.txt"
git merge --no-commit --no-ff "upstream/{UPSTREAM_REF}"
```

If conflicts occur, batch the audit before resolving any file:

```bash
git diff --name-only --diff-filter=U > "$ARTIFACT_DIR/conflicted-files.txt"
while IFS= read -r file; do
  printf '\n## %s\n' "$file"
  git log --oneline "$MB..origin/{SKIA_BASE_BRANCH}" -- "$file"
done < "$ARTIFACT_DIR/conflicted-files.txt" \
  > "$ARTIFACT_DIR/conflict-fork-history.md"
```

Classify every fork patch touching a conflict:

- **Upstreamed** — retain upstream's equivalent or improved form and record its SHA.
- **Not upstreamed** — reapply the fork behavior on top of target changes.
- **Obsolete by design** — use only when replacement behavior is proven and record the evidence.

Call something a fork patch only when a commit in `MB..origin/{SKIA_BASE_BRANCH}` introduced or
changed it. Behavior inherited from the old upstream milestone is not a fork patch merely because
the fork relied on it; if target removes that behavior, handle it later as a compatibility
adaptation.

Never resolve an entire source, build, or dependency file with blanket `ours`/`theirs` before
classifying all fork changes in it.

### Audit dependencies against the fork base

Compare the complete fork and target `DEPS` files:

```bash
git show "origin/{SKIA_BASE_BRANCH}:DEPS" > "$ARTIFACT_DIR/deps-fork.txt"
git show "upstream/{UPSTREAM_REF}:DEPS" > "$ARTIFACT_DIR/deps-target.txt"
diff -u "$ARTIFACT_DIR/deps-fork.txt" "$ARTIFACT_DIR/deps-target.txt"
```

Account for every revision and enabled/commented-state difference:

| Decision | Required evidence |
|---|---|
| Preserve fork | A fork patch, build file, security update, or product choice depends on it |
| Accept target | Phase 02's source-backed version comparison rules out an unexplained downgrade, and no fork customization depends on the old state |
| Compatibility roll | Target source uses dependency API absent from the fork revision |

For a compatibility-sensitive revision, inspect the upstream roll commit and its coupled source
changes, then verify the selected revision contains every required field/function. Preserving every
pin unconditionally is as unsafe as accepting every target pin.

Update `$ARTIFACT_DIR/skia-dependency-decisions.md` with the final merged dispositions. Replace
provisional rows rather than appending a second conclusion. A row that says accept-target while
merged `DEPS` retains the fork revision is a gate failure.

### Complete the merge

Before committing:

- Verify added/deleted sources against GN build lists.
- Verify C API and fork build targets survived.
- Verify every conflict and fork patch has a recorded disposition.
- Compare final `DEPS` against both the fork base and target, then confirm every dependency-decision
  row names the revision and enabled/commented state actually present in the merged file.
- Scope `git diff --check` findings to this update's own fork-authored changes and conflict
  resolutions, using the exact target upstream SHA and previous fork patches to attribute them.
  Preserve upstream formatting verbatim; do not edit unrelated imported lines or historical fork
  patches to silence a whole-merge whitespace check. Confirm no unresolved paths remain.

Create the required two-parent merge commit. Verify its parents are the selected dotnet/skia base and
the target upstream commit. Build-driven dependency or C API adaptations belong in later, separate
commits after their need is proven.

### Audit the complete fork delta

Conflict resolution is not enough: a whole-file resolution can drop a separate non-conflicting
fork patch. Return to the parent repository root and generate the diff-of-diffs audit after the
merge:

```bash
python3 "${SKIA_SYNC_SKILL_DIR:-.agents/skills/update-skia}/scripts/audit_fork_patches.py" \
  --skia-root "${GITHUB_WORKSPACE:-$PWD}/externals/skia" \
  --old-upstream "$SKIA_SYNC_SKIA_BASE_UPSTREAM_SHA" \
  --new-upstream "$SKIA_SYNC_TARGET_UPSTREAM_SHA" \
  --fork-base "$SKIA_SYNC_SKIA_BASE_SHA" \
  --merged-head HEAD \
  --output "$ARTIFACT_DIR/skia-fork-patch-audit.md"
```

Inspect both old and new patches for every table row. Replace every `TODO` with a valid final
disposition and concrete source/commit evidence, then rerun with `--validate`. Reapply or adapt any
patch that was neither upstreamed nor intentionally obsolete. Never infer integrity from commit or
file counts alone.

Review this update's own changes against the exact target upstream and previous fork patches;
do not justify needless cosmetic differences as `intentional-addition`. Undo those cosmetic edits.

## Gate

- Parent and dotnet/skia feature branches have the resolved bases.
- The merge commit has exactly two parents.
- Every fork patch and dependency difference is classified.
- `audit_fork_patches.py --validate` passes with no provisional decisions.
- C API and build configuration survive intact.
- Analysis artifacts still agree with the merged tree.
