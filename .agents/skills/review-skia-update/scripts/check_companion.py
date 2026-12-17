"""Collect reviewable files from the companion SkiaSharp PR.

Generator-owned ``*.generated.cs`` changes are counted as unchanged unless they
edit source-controlled ``///`` documentation comments, which remain reviewable.
"""
from common import eprint, git, report_section, save_diff, section


def has_documentation_changes(diff):
    return any(line[:1] in "+-" and line[1:].lstrip().startswith("///")
               for line in diff.splitlines())


def run_check(repo_root, base_ref, pr_ref, output_dir):
    eprint("▸ Companion PR file analysis")
    merge_base = git(["merge-base", base_ref, pr_ref], repo_root).strip()
    eprint(f"   Merge base: {merge_base[:12]}")
    span = f"{merge_base}..{pr_ref}"

    entries = []
    for line in git(["diff", "--name-status", span], repo_root).splitlines():
        status, *paths = line.split("\t")
        # Renames and copies list old and new paths; the new path is the reviewed file.
        entries.append((status, paths[-1], paths))

    groups = {"added": [], "changed": []}
    skipped = 0
    for status, path, paths in sorted(entries, key=lambda entry: entry[1]):
        diff = git(["diff", span, "--", *paths], repo_root).strip()
        if path.endswith(".generated.cs") and not has_documentation_changes(diff):
            skipped += 1
        elif status == "A":
            groups["added"].append({"path": path, "diff": diff})
        elif status[0] in "MRCT":
            groups["changed"].append({"path": path, "diff": diff})
        # Deletions are not expected in a companion PR and carry nothing to annotate.

    for group, items in groups.items():
        for item in items:
            save_diff(f"{output_dir}/companion-pr", f"{group}-{item['path']}.diff", item["diff"])
    result = section(skipped, **groups)
    eprint(f"  Total files in PR: {len(entries)}; generator-owned skipped: {skipped}")
    report_section("Companion PR", result)
    return result
