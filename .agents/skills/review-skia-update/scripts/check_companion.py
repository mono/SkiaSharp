"""Collect reviewable files from the companion SkiaSharp PR.

Changes to ``*.generated.cs`` files inside the generator-verified trees are
counted as unchanged unless they edit source-controlled ``///`` documentation
comments, which remain reviewable. Every other change, including deletions, is
reviewable.
"""
from check_generated_files import PROJECTS
from common import eprint, git, report_section, save_diff, section

VERIFIED_TREES = tuple(f"binding/{project}/Generated/" for _, _, project in PROJECTS)


def generator_owned(path, diff):
    return (path.startswith(VERIFIED_TREES) and path.endswith(".generated.cs")
            and not has_documentation_changes(diff))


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

    groups = {"added": [], "removed": [], "changed": []}
    skipped = 0
    for status, path, paths in sorted(entries, key=lambda entry: entry[1]):
        diff = git(["diff", span, "--", *paths], repo_root).strip()
        if generator_owned(path, diff):
            skipped += 1
            continue
        group = {"A": "added", "D": "removed"}.get(status[0], "changed")
        groups[group].append({"path": path, "diff": diff})

    for group, items in groups.items():
        for item in items:
            save_diff(f"{output_dir}/companion-pr", f"{group}-{item['path']}.diff", item["diff"])
    result = section(skipped, **groups)
    eprint(f"  Total files in PR: {len(entries)}; generator-owned skipped: {skipped}")
    report_section("Companion PR", result)
    return result
