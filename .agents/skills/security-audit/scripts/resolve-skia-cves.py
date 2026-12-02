#!/usr/bin/env python3
"""Enrich an audit with Skia CVE candidates and reviewed-fix ancestry per support line."""
import argparse
import copy
import json
import re
import subprocess
import sys
from pathlib import Path

from skia_cve_evidence import highest_severity, verified_fixed


def git(repo, *args):
    result = subprocess.run(
        ["git", "-C", str(repo), *args], text=True, capture_output=True, check=False
    )
    if result.returncode:
        raise RuntimeError(f"git {' '.join(args)}: {result.stderr.strip()}")
    return result.stdout.strip()


def ancestor(repo, commit, pin):
    result = subprocess.run(
        ["git", "-C", str(repo), "merge-base", "--is-ancestor", commit, pin],
        text=True, capture_output=True, check=False,
    )
    if result.returncode not in (0, 1):
        raise RuntimeError(result.stderr.strip())
    return result.returncode == 0


def walk(value):
    if isinstance(value, dict):
        yield value
        for child in value.values():
            yield from walk(child)
    elif isinstance(value, list):
        for child in value:
            yield from walk(child)


def hints(cve, records):
    bugs = set(str(b) for b in cve.get("bugIds", []))
    if cve.get("bugId"):
        bugs.add(str(cve["bugId"]))
    milestones = set()
    versions = set()
    for record in [cve, *records]:
        for node in walk(record):
            for value in node.values():
                if isinstance(value, str):
                    bugs.update(re.findall(
                        r"(?:issues\.chromium\.org/issues/|crbug\.com/|"
                        r"bugs\.chromium\.org/p/chromium/issues/detail\?id=)(\d+)", value
                    ))
            version = node.get("versionEndExcluding")
            criteria = node.get("criteria", "")
            if version and criteria.startswith("cpe:2.3:a:google:chrome:"):
                versions.add(version)
            for key in ("chrome_version", "chromeVersion"):
                if node.get(key):
                    versions.add(node[key])
            for key in ("bug_id", "bugId"):
                if node.get(key) and str(node[key]).isdigit():
                    bugs.add(str(node[key]))
            milestone = node.get("milestone") or node.get("fixMilestone")
            if milestone and re.fullmatch(r"m?\d+", str(milestone)):
                milestones.add(int(str(milestone).lstrip("m")))
    for version in versions:
        if re.fullmatch(r"\d+(?:\.\d+)+", version):
            milestones.add(int(version.split(".")[0]))
    return sorted(bugs), sorted(milestones), sorted(versions)


def discover_lines(repo, remote):
    support = json.loads(git(repo, "show", f"{remote}/main:scripts/infra/docs/versions.json")).get("support", {})
    supported = list(dict.fromkeys(support.get("stable", []) + support.get("preview", [])))
    if not supported:
        raise ValueError("No explicit support lines; supply --line for every supported branch")
    versions = git(repo, "show", f"{remote}/main:scripts/VERSIONS.txt")
    main_version = re.search(r"^SkiaSharp\s+nuget\s+(\d+\.\d+)\.", versions, re.M)
    if not main_version:
        raise ValueError("Cannot read main's SkiaSharp version")
    refs = set(git(repo, "for-each-ref", "--format=%(refname:short)", f"refs/remotes/{remote}").splitlines())
    lines = [("main", f"{remote}/main")]
    for version in supported:
        if not re.fullmatch(r"\d+\.\d+", version):
            raise ValueError(f"Invalid supported line: {version}")
        branch = f"release/{version}.x"
        ref = f"{remote}/{branch}"
        if ref not in refs and version == main_version[1]:
            # A preview can still live only on main, before Release Prepare cuts its branch.
            ref = f"{remote}/main"
        lines.append((branch, ref))
    return lines


def snapshot(repo, skia, branch, ref):
    line = {"branch": branch, "sourceRef": ref}
    try:
        line["parentCommit"] = git(repo, "rev-parse", "--verify", f"{ref}^{{commit}}")
        tree = git(repo, "ls-tree", line["parentCommit"], "--", "externals/skia").split()
        if len(tree) != 4 or tree[:2] != ["160000", "commit"]:
            raise ValueError("externals/skia is not a gitlink")
        line["skiaCommit"] = tree[2]
        header = git(skia, "show", f"{tree[2]}:include/core/SkMilestone.h")
        line["milestone"] = int(re.search(r"#define\s+SK_MILESTONE\s+(\d+)", header)[1])
    except (RuntimeError, ValueError, TypeError) as error:
        line["note"] = f"Line could not be verified: {error}"
    return line


def resolve(report, repo, skia, lines, records, reviewed):
    if Path(git(skia, "rev-parse", "--show-toplevel")).resolve() != skia.resolve():
        raise ValueError("--skia must be an initialized Skia repository, not the parent checkout")
    indexed = {}
    for record in records:
        cid = record.get("id") or record.get("cve_id") or record.get("cveId")
        if not cid:
            raise ValueError("CVE source record missing ID")
        indexed.setdefault(cid, []).append(record)
    findings = [f for f in report["findings"] if f["dependency"] == "skia"]
    if len(findings) != 1:
        raise ValueError("Expected exactly one skia finding")
    finding = findings[0]
    cves = finding.get("cves", []) + finding.get("nonChromeCves", [])
    if not isinstance(reviewed, dict) or set(reviewed) - {c["id"] for c in cves}:
        raise ValueError("Reviewed fixes must be a mapping keyed by CVE IDs present in the report")
    missing = set(indexed) - {c["id"] for c in cves}
    if missing:
        raise ValueError(f"Source CVEs missing from report (do not drop them): {', '.join(sorted(missing))}")
    snapshots = [snapshot(repo, skia, branch, ref) for branch, ref in lines]
    report["meta"]["skiaLines"] = snapshots
    shallow = git(skia, "rev-parse", "--is-shallow-repository") == "true"
    for cve in cves:
        bugs, milestones, versions = hints(cve, indexed.get(cve["id"], []))
        cve["bugIds"] = bugs
        cve["fixMilestoneHints"] = milestones
        cve["chromeFixVersions"] = versions
        cve["fixMilestone"] = f"m{min(milestones)}" if milestones else None
        if bugs:
            cve["bugId"] = bugs[0]
            cve["bugUrl"] = f"https://issues.chromium.org/issues/{bugs[0]}"
        elif not cve.get("bugIdNote"):
            cve["bugIdNote"] = "No Chromium bug ID in supplied NVD or Chrome Releases records."
        candidates = set()
        for bug in bugs:
            candidates.update(git(
                skia, "log", "--all", "--extended-regexp",
                f"--grep=(^|[^0-9]){bug}([^0-9]|$)", "--format=%H",
            ).splitlines())
        cve["candidateFixes"] = [
            {"commit": sha, "title": git(skia, "show", "-s", "--format=%s", sha)}
            for sha in sorted(candidates)
        ]
        verification = reviewed.get(cve["id"])
        commits = []
        if verification is not None:
            if not isinstance(verification, dict):
                raise ValueError(f"{cve['id']}: reviewed fix entry must be an object")
            commits = verification.get("commits", [])
            evidence = verification.get("evidence")
            if (not isinstance(commits, list) or not commits
                    or not isinstance(evidence, str) or not evidence.strip()):
                raise ValueError(f"{cve['id']}: reviewed fixes need commits and review evidence")
            for commit in commits:
                if not isinstance(commit, str) or not re.fullmatch(r"[0-9a-f]{40}|[0-9a-f]{64}", commit):
                    raise ValueError(f"{cve['id']}: use full fix SHAs")
                if git(skia, "rev-parse", "--verify", f"{commit}^{{commit}}") != commit:
                    raise ValueError(f"{cve['id']}: invalid fix commit {commit}")
            if len(set(commits)) != len(commits):
                raise ValueError(f"{cve['id']}: duplicate fix commits")
        # Never promote grep candidates or reuse an earlier report's unverified verdict.
        cve.pop("fixVerification", None)
        cve["fixCommit"] = commits[0] if commits else None
        cve["fixCommitTitle"] = git(skia, "show", "-s", "--format=%s", commits[0]) if commits else None
        cve["fixCommitNote"] = "Reviewed fix set; see fixVerification." if commits else (
            "Bug-message matches are candidates only; inspect the patch and advisory, then supply --verified-fixes."
        )
        if commits:
            cve["fixVerification"] = copy.deepcopy(verification)
        cve["lines"] = []
        for base in snapshots:
            line = dict(base, assessment="needs_review", fixAncestry=[])
            if commits and not base.get("note"):
                line["fixAncestry"] = [
                    {"commit": commit, "isAncestor": ancestor(skia, commit, base["skiaCommit"])}
                    for commit in commits
                ]
                if all(a["isAncestor"] for a in line["fixAncestry"]):
                    line["assessment"] = "already_fixed"
                else:
                    line["note"] = (
                        "Reviewed fix not an ancestor; investigate cherry-picks, introduction and reachability."
                        + (" Skia history is shallow; fetch full history." if shallow else "")
                    )
            elif not line.get("note"):
                line["note"] = "No reviewed fix commit; milestone ordering is only a hint."
            cve["lines"].append(line)
        cve["assessment"] = "already_fixed"
        if not verified_fixed(cve, snapshots):
            cve["assessment"] = "needs_review"
        cve["inOurTree"] = next(
            (line["assessment"] == "already_fixed" if line["fixAncestry"] else None
             for line in cve["lines"] if line["branch"] == "main"), None
        )
    if cves:
        finding["status"] = "clean" if all(verified_fixed(c) for c in cves) else "needs_attention"
        finding["action"] = (
            "No unresolved Skia CVEs in the assessed lines." if finding["status"] == "clean"
            else "Review unresolved Skia CVEs and per-line ancestry; retain severity until verified."
        )
    counts = {status: sum(f.get("status") == status for f in report["findings"])
              for status in ("needs_attention", "undiscovered", "false_positive", "clean")}
    for key, status in (("needsAttention", "needs_attention"), ("undiscovered", "undiscovered"),
                        ("falsePositive", "false_positive"), ("clean", "clean")):
        report["summary"][key] = counts[status]
    report["summary"]["totalCves"] = sum(
        len(f.get("cves", [])) + len(f.get("nonChromeCves", [])) for f in report["findings"]
    )
    report["summary"]["highestSeverity"] = highest_severity(report)
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    parser.add_argument("--repo", type=Path, default=Path.cwd())
    parser.add_argument("--skia", type=Path)
    parser.add_argument("--remote", default="origin")
    parser.add_argument("--line", action="append", default=[], metavar="BRANCH=REF",
                        help="Explicit complete line scope, replacing support discovery")
    parser.add_argument("--nvd", type=Path, action="append", default=[],
                        help="Raw NVD API page; repeat for every page")
    parser.add_argument("--chrome-releases", type=Path)
    parser.add_argument("--verified-fixes", type=Path,
                        help='Reviewed mapping: {"CVE-...": {"commits": ["full SHA"], "evidence": "patch review"}}')
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    try:
        report = json.loads(args.report.read_text())
        records = []
        pages = [json.loads(path.read_text()) for path in args.nvd]
        if pages:
            starts = set()
            total = pages[0]["totalResults"]
            covered = set()
            for page in pages:
                start = page["startIndex"]
                if start in starts or page["totalResults"] != total:
                    raise ValueError("Duplicate or inconsistent NVD pages")
                starts.add(start)
                covered.update(range(start, start + len(page["vulnerabilities"])))
                records.extend(v["cve"] for v in page["vulnerabilities"])
            if covered != set(range(total)):
                raise ValueError("Incomplete NVD pagination; supply every page")
        if args.chrome_releases:
            records.extend(json.loads(args.chrome_releases.read_text())["structured_cves"])
        reviewed = json.loads(args.verified_fixes.read_text()) if args.verified_fixes else {}
        lines = [tuple(item.split("=", 1)) for item in args.line] if args.line else discover_lines(args.repo, args.remote)
        if any(len(line) != 2 or not all(line) for line in lines) or len({b for b, _ in lines}) != len(lines):
            raise ValueError("--line requires unique BRANCH=REF entries")
        result = resolve(report, args.repo, args.skia or args.repo / "externals/skia", lines, records, reviewed)
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(json.dumps(result, indent=2) + "\n")
        print(f"Wrote {args.output}; {len(lines)} lines, unresolved CVEs retain their severity.")
    except (OSError, ValueError, KeyError, RuntimeError) as error:
        parser.exit(1, f"Resolution failed: {error}\n")


if __name__ == "__main__":
    main()
