#!/usr/bin/env python3
"""Prepare pinned evidence and package the skill's annotated review."""
import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import urlopen

from common import GROUPS, NUMBER, SHA, TRUSTED_BASE, gh_api, is_current, public_pr

HERE = Path(__file__).resolve().parent
SECTIONS = ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr")
RAW_DATA = "https://raw.githubusercontent.com/dotnet/SkiaSharp/aw-data/skia-sync"


def select_sdk(number):
    if not NUMBER.fullmatch(number):
        raise ValueError("Invalid companion PR number")
    pr = public_pr("dotnet/SkiaSharp", number)
    if not (SHA.fullmatch(pr["baseRefOid"]) and TRUSTED_BASE.fullmatch(pr["baseRefName"])):
        raise ValueError("Expected a trusted SkiaSharp base branch")
    url = f"https://raw.githubusercontent.com/dotnet/SkiaSharp/{pr['baseRefOid']}/global.json"
    with urlopen(url, timeout=30) as response:
        version = json.load(response)["sdk"]["version"]
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.-]+)?", version):
        raise ValueError("Invalid .NET SDK pin")
    with open(os.environ["GITHUB_OUTPUT"], "a") as outputs:
        print(f"version={version}", file=outputs)


def report_path(pr, skia, companion):
    return Path(str(pr)) / f"{skia}-{companion}.json"


def run_title(pr, companion, skia, companion_sha):
    """Must match the workflow's run-name; PR numbers matter if a PR is recreated at the same heads."""
    return f"Skia review {pr}/{companion} {skia}-{companion_sha}"


def previously_uploaded(pr, companion, skia, companion_sha):
    """Cover the gap between a successful upload and the aw-data push."""
    repo = os.environ["GITHUB_REPOSITORY"]
    title = run_title(pr, companion, skia, companion_sha)
    runs = json.loads(subprocess.check_output(
        ["gh", "api", "--method", "GET",
         f"repos/{repo}/actions/workflows/review-skia-sync.lock.yml/runs",
         "-f", "branch=main", "-f", "status=success",
         "-f", "per_page=100", "--paginate", "--slurp"], text=True,
    ))
    for page in runs:
        for run in page["workflow_runs"]:
            if run["display_title"] != title or str(run["id"]) == os.environ["GITHUB_RUN_ID"]:
                continue
            attempt = run["run_attempt"]
            names = {f"aw-data-{attempt}"}
            if attempt == 1:
                names.add("aw-data")  # Legacy runs without an attempt-qualified artifact.
            pages = gh_api(
                f"repos/{repo}/actions/runs/{run['id']}/artifacts?per_page=100", "--paginate", "--slurp",
            )
            if any(artifact["name"] in names and not artifact["expired"]
                   for page in pages for artifact in page["artifacts"]):
                return True
    return False


def validated_report(path):
    subprocess.run([sys.executable, HERE / "validate-skia-review.py", path], check=True)
    report = json.loads(path.read_text())
    meta = report["meta"]
    if (meta["repo"] != "dotnet/skia" or meta["skiasharpPrNumber"] != report["companionPr"]["prNumber"]
            or not {"companionHead", "companionBase", "oldUpstream", "generator"} <= meta["shas"].keys()):
        raise ValueError("Report lacks matching automated revision provenance")
    return report


def annotate(raw, notes):
    meta = {key: raw["meta"][key] for key in
            ("skiaPrNumber", "skiasharpPrNumber", "upstreamBranch", "oldUpstreamBranch",
             "analyzedAt", "shas")}
    report = {"meta": {"schemaVersion": "1.0", "repo": "dotnet/skia", **meta}}
    prose = ("summary", "recommendations")
    report.update({key: notes[key] for key in (*prose, "riskAssessment")})
    for section in SECTIONS:
        evidence = raw[section]
        annotation = notes[section]
        target = {key: value for key, value in evidence.items() if key != "generatorLog"}
        target.update({key: annotation[key] for key in prose})
        identity = "name" if section == "depsAudit" else "path"
        for group in GROUPS:
            entries = target.get(group, [])
            comments = annotation.get(group, {})
            if comments.keys() != {item[identity] for item in entries}:
                raise ValueError(f"{section}.{group} annotations must match all evidence items")
            for entry in entries:
                item_note = comments[entry[identity]]
                entry["summary"] = item_note["summary"]
                if "relatedFiles" in item_note and identity == "path":
                    entry["relatedFiles"] = item_note["relatedFiles"]
        report[section] = target
    return report


def checked(args):
    pr, companion, skia_sha, companion_sha, *rest = args
    if (not all(NUMBER.fullmatch(value) for value in (pr, companion, *rest))
            or not all(SHA.fullmatch(value) for value in (skia_sha, companion_sha))):
        raise ValueError("Expected positive PR numbers, milestone, and two full head SHAs")
    return args


def published(pr, skia_sha, companion_sha):
    try:
        with urlopen(f"{RAW_DATA}/{report_path(pr, skia_sha, companion_sha)}", timeout=30):
            return True
    except HTTPError as error:
        if error.code != 404:
            raise
        return False


def gate(args, *, force=False):
    """Decide in pre-activation whether this pair still needs a review.

    ``force`` re-reviews an already reviewed pair, but never a stale one.
    """
    pr, companion, skia_sha, companion_sha = checked(args)
    if not is_current(pr, companion, skia_sha, companion_sha):
        reason = "the requested heads no longer identify an open PR pair"
    elif force:
        reason = None
    elif published(pr, skia_sha, companion_sha):
        reason = "a review is already published for this pair"
    elif previously_uploaded(pr, companion, skia_sha, companion_sha):
        reason = "a successful run already uploaded this pair; replay persistence if needed"
    else:
        reason = None
    if reason:
        print(f"Skipping review: {reason}.")
    with open(os.environ["GITHUB_OUTPUT"], "a") as outputs:
        print(f"skip={'true' if reason else 'false'}", file=outputs)


def prepare(work, args, *, local=False):
    pr, companion, skia_sha, companion_sha, milestone = checked(args)
    if work.exists():
        raise ValueError(f"Review evidence directory already exists: {work}")
    collected = subprocess.run(
        [sys.executable, HERE / "run_review.py", "--skia-pr", pr, "--skiasharp-pr", companion,
         "--milestone", milestone, "--skia-head", skia_sha, "--skiasharp-head", companion_sha,
         "--output-dir", work, *(["--local"] if local else [])],
    )
    evidence = work / "raw-results.json"
    if collected.returncode or not evidence.exists():
        sys.exit(f"Preparation failed; diagnostics are in {work}")
    digest = hashlib.sha256(evidence.read_bytes()).hexdigest()
    if local:
        (work / "evidence.sha256").write_text(digest + "\n")
    else:
        with open(os.environ["GITHUB_OUTPUT"], "a") as outputs:
            print(f"digest={digest}", file=outputs)


def finalize(evidence, notes, dest, digest=None):
    raw_bytes = evidence.read_bytes()
    local = digest is None
    if local:
        digest = (evidence.parent / "evidence.sha256").read_text().strip()
    if hashlib.sha256(raw_bytes).hexdigest() != digest:
        raise ValueError("Prepared evidence changed after collection")
    report = annotate(json.loads(raw_bytes), json.loads(notes.read_text()))
    meta = report["meta"]
    path = dest / report_path(meta["skiaPrNumber"], meta["shas"]["prHead"], meta["shas"]["companionHead"])
    path.parent.mkdir(parents=True, exist_ok=True)
    pending = path.with_suffix(".pending")
    pending.write_text(json.dumps(report, ensure_ascii=False) + "\n")
    try:
        validated_report(pending)
        pending.replace(path)
    finally:
        pending.unlink(missing_ok=True)
    print(f"Review JSON: {path}")
    if local:
        subprocess.run([sys.executable, HERE / "render-skia-review.py", path], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    sdk = commands.add_parser("sdk")
    sdk.add_argument("skiasharp_pr")
    check = commands.add_parser("gate")
    check.add_argument("inputs", nargs=4)
    check.add_argument("--force", action="store_true")
    prep = commands.add_parser("prepare")
    prep.add_argument("work", type=Path)
    prep.add_argument("inputs", nargs=5)
    prep.add_argument("--local", action="store_true")
    finish = commands.add_parser("finalize")
    for name in ("evidence", "notes", "dest"):
        finish.add_argument(name, type=Path)
    finish.add_argument("digest", nargs="?")
    args = parser.parse_args()
    if args.command == "sdk":
        select_sdk(args.skiasharp_pr)
    elif args.command == "gate":
        gate(args.inputs, force=args.force)
    elif args.command == "prepare":
        prepare(args.work, args.inputs, local=args.local)
    else:
        finalize(args.evidence, args.notes, args.dest, args.digest)


if __name__ == "__main__":
    main()
