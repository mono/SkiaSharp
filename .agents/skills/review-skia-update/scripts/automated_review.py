#!/usr/bin/env python3
"""Prepare pinned evidence and package the skill's annotated review."""
import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
from datetime import datetime, timedelta, timezone
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import urlopen

HERE = Path(__file__).resolve().parent
SECTIONS = ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr")
GROUPS = ("added", "removed", "changed")
RAW_DATA = "https://raw.githubusercontent.com/dotnet/SkiaSharp/aw-data/skia-sync"


def select_sdk(number):
    from run_review import public_pr

    if not re.fullmatch(r"[1-9][0-9]*", number):
        raise ValueError("Invalid companion PR number")
    pr = public_pr("dotnet/SkiaSharp", number)
    if not re.fullmatch(r"[a-f0-9]{40}", pr["baseRefOid"]) or not re.fullmatch(
        r"main|release/[0-9]+\.[0-9]+\.x", pr["baseRefName"]
    ):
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


def previously_uploaded(skia, companion):
    """Cover the gap between a successful upload and the aw-data push."""
    repo = os.environ["GITHUB_REPOSITORY"]
    title = f"Skia review {skia}-{companion}"
    since = (datetime.now(timezone.utc) - timedelta(days=14)).strftime("%Y-%m-%d")
    runs = json.loads(subprocess.check_output(
        ["gh", "api", "--method", "GET",
         f"repos/{repo}/actions/workflows/review-skia-sync.lock.yml/runs",
         "-f", "branch=main", "-f", "status=success", "-f", f"created=>={since}",
         "-f", "per_page=100", "--paginate", "--slurp"], text=True,
    ))
    for page in runs:
        for run in page["workflow_runs"]:
            if run["display_title"] != title or str(run["id"]) == os.environ["GITHUB_RUN_ID"]:
                continue
            artifacts = json.loads(subprocess.check_output(
                ["gh", "api", f"repos/{repo}/actions/runs/{run['id']}/artifacts?name=skia-sync-review"],
                text=True,
            ))
            if any(not artifact["expired"] for artifact in artifacts["artifacts"]):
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


def prepare(work, args, *, local=False):
    pr, companion, skia_sha, companion_sha, milestone = args
    if (not all(re.fullmatch(r"[1-9][0-9]*", value) for value in (pr, companion, milestone))
            or not all(re.fullmatch(r"[a-f0-9]{40}", value) for value in (skia_sha, companion_sha))):
        raise ValueError("Expected positive PR numbers, milestone, and two full head SHAs")
    if not local:
        try:
            with urlopen(f"{RAW_DATA}/{report_path(pr, skia_sha, companion_sha)}", timeout=30):
                print("Review already published for this revision pair.")
                return
        except HTTPError as error:
            if error.code != 404:
                raise
        if previously_uploaded(skia_sha, companion_sha):
            print("A successful run already uploaded this pair; use persistence replay if needed.")
            return
    if work.exists():
        raise ValueError(f"Review evidence directory already exists: {work}")
    collected = subprocess.run(
        [sys.executable, HERE / "run_review.py", "--skia-pr", pr, "--skiasharp-pr", companion,
         "--milestone", milestone, "--skia-head", skia_sha, "--skiasharp-head", companion_sha,
         "--output-dir", work, *(["--local"] if local else [])],
    )
    if collected.returncode:
        sys.exit(f"Preparation failed; diagnostics are in {work}")
    evidence = work / "raw-results.json"
    if evidence.exists():
        digest = hashlib.sha256(evidence.read_bytes()).hexdigest()
        if local:
            (work / "evidence.sha256").write_text(digest + "\n")
        else:
            with open(os.environ["GITHUB_OUTPUT"], "a") as outputs:
                print(f"digest={digest}", file=outputs)
    elif local:
        raise ValueError("No evidence was collected for the requested heads")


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
    elif args.command == "prepare":
        prepare(args.work, args.inputs, local=args.local)
    else:
        finalize(args.evidence, args.notes, args.dest, args.digest)


if __name__ == "__main__":
    main()
