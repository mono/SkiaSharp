"""Compare the fork's patches on upstream before and after the sync (diff-of-diffs).

The old delta is old-upstream..base and the new delta is new-upstream..PR head.
Files outside the interop directories form ``upstreamIntegrity`` (should rarely
change); files inside them form ``interopIntegrity`` (expected to change).
"""
import subprocess
import tempfile
from pathlib import Path

from common import eprint, git, report_section, save_diff, section

INTEROP_DIRS = ("include/c/", "include/xamarin/", "src/c/", "src/xamarin/")


def patch_content(diff):
    """Only +/- lines, so moved hunks and shifted line numbers compare equal."""
    return [line for line in diff.splitlines()
            if line[:1] in "+-" and not line.startswith(("+++ ", "--- "))]


def diff_patches(old, new):
    """Show how the fork's patch for one file changed between the two deltas."""
    with tempfile.TemporaryDirectory() as work:
        old_file, new_file = Path(work, "old.diff"), Path(work, "new.diff")
        old_file.write_text(old)
        new_file.write_text(new)
        result = subprocess.run(["git", "diff", "--no-index", old_file, new_file],
                                capture_output=True, text=True)
    # git diff --no-index exits 1 when the inputs differ and >1 on error.
    if result.returncode > 1:
        raise RuntimeError(f"git diff --no-index failed (exit {result.returncode}): {result.stderr}")
    labels = {"--- ": "--- old-patch (skiasharp vs old-upstream)",
              "+++ ": "+++ new-patch (pr-head vs new-upstream)"}
    return "\n".join(labels.get(line[:4], line) for line in result.stdout.strip().splitlines()
                     if not line.startswith(("diff --git ", "index ")))


def diff_of_diffs(skia_root, old_span, new_span, direct_span, upstream_span, paths, label, output_dir):
    def file_diff(span, path):
        return git(["diff", span, "--", path], skia_root).strip()

    old_files = git(["diff", "--name-only", old_span, "--", *paths], skia_root).splitlines()
    new_files = git(["diff", "--name-only", new_span, "--", *paths], skia_root).splitlines()
    added = [{"path": path, "diff": file_diff(new_span, path)}
             for path in sorted(set(new_files) - set(old_files))]
    removed = [{"path": path, "diff": file_diff(old_span, path)}
               for path in sorted(set(old_files) - set(new_files))]
    changed, unchanged = [], 0
    for path in sorted(set(old_files) & set(new_files)):
        old, new = file_diff(old_span, path), file_diff(new_span, path)
        if patch_content(old) == patch_content(new):
            unchanged += 1
            continue
        changed.append({"path": path, "diff": file_diff(direct_span, path),
                        "oldDiff": old, "newDiff": new, "patchDiff": diff_patches(old, new)})

    directory = Path(output_dir, f"{label}-integrity")
    for group, items in (("added", added), ("removed", removed)):
        for item in items:
            save_diff(directory, f"{group}-{item['path']}.diff", item["diff"])
    # The agent runs without network, so record how upstream changed each file whose
    # patch was dropped; it is the evidence for whether the patch was upstreamed.
    for item in removed:
        save_diff(directory, f"removed-{item['path']}.upstream.diff", file_diff(upstream_span, item["path"]))
    for item in changed:
        for kind, key in (("old", "oldDiff"), ("new", "newDiff"), ("patch", "patchDiff")):
            save_diff(directory, f"changed-{item['path']}.{kind}.diff", item[key])

    result = section(unchanged, added=added, removed=removed, changed=changed)
    eprint(f"  [{label}] Old delta: {len(old_files)} | New delta: {len(new_files)}")
    report_section(label, result)
    return result


def run_check(skia_root, old_upstream, new_upstream, base_sha, pr_head, output_dir):
    spans = (f"{old_upstream}..{base_sha}", f"{new_upstream}..{pr_head}", f"{base_sha}..{pr_head}",
             f"{old_upstream}..{new_upstream}")
    eprint("▸ Upstream integrity (outside interop dirs)")
    upstream = diff_of_diffs(skia_root, *spans, [".", *(f":(exclude){d}" for d in INTEROP_DIRS)],
                             "upstream", output_dir)
    eprint("▸ Interop integrity (inside interop dirs)")
    interop = diff_of_diffs(skia_root, *spans, list(INTEROP_DIRS), "interop", output_dir)
    return {"upstreamIntegrity": upstream, "interopIntegrity": interop}
