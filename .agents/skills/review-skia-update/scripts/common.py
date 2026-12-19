"""Helpers shared by the Skia review scripts."""
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path
from urllib.request import Request, urlopen

SHA = re.compile(r"[a-f0-9]{40}")
NUMBER = re.compile(r"[1-9][0-9]*")
TRUSTED_BASE = re.compile(r"main|release/[0-9]+\.[0-9]+\.x")
SYNC_BRANCH = re.compile(r"skia-sync/(?:main|m[0-9]+|release-[0-9]+\.[0-9]+\.x)")
UPSTREAM_REF = re.compile(r"main|chrome/m[0-9]+")
GROUPS = ("added", "removed", "changed")
MARKS = {"added": "+", "removed": "-", "changed": "~"}


def eprint(*args):
    print(*args, file=sys.stderr)


def git(args, cwd, *, check=True):
    """Run git quietly and return stdout; failures raise with git's stderr."""
    result = subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True)
    if check and result.returncode:
        raise RuntimeError(f"git {' '.join(args)} failed (exit {result.returncode}): {result.stderr.strip()}")
    return result.stdout


def git_ok(args, cwd):
    """Run a git predicate such as ``merge-base --is-ancestor``."""
    return subprocess.run(["git", *args], cwd=cwd, capture_output=True).returncode == 0


def git_progress(args, cwd):
    """Run a slow git command with its progress streamed to stderr."""
    start = time.monotonic()
    eprint(f"   $ git {' '.join(args)}")
    result = subprocess.run(["git", *args], cwd=cwd, stdout=subprocess.PIPE, text=True)
    if (elapsed := time.monotonic() - start) >= 5:
        eprint(f"   (took {elapsed:.0f}s)")
    if result.returncode:
        raise RuntimeError(f"git {' '.join(args)} failed (exit {result.returncode})")
    return result.stdout


def gh_api(endpoint, *args, data=None):
    """Call the authenticated GitHub API through gh and return parsed JSON."""
    command = ["gh", "api", endpoint, *args]
    if data is not None:
        command.extend(["--input", "-"])
    return json.loads(subprocess.check_output(
        command, input=json.dumps(data) if data is not None else None, text=True,
    ))


def is_current(skia_pr, skiasharp_pr, skia_head, skiasharp_head):
    """True while both PRs are open at exactly the given heads."""
    for repo, number, head in (("dotnet/skia", skia_pr, skia_head),
                               ("dotnet/SkiaSharp", skiasharp_pr, skiasharp_head)):
        pr = gh_api(f"repos/{repo}/pulls/{number}")
        if pr["state"] != "open" or pr["head"]["sha"] != head:
            return False
    return True


def public_pr(repo, number):
    request = Request(f"https://api.github.com/repos/{repo}/pulls/{number}")
    # Shared runners exhaust the anonymous rate limit; use a token when one is available.
    if token := os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN"):
        request.add_header("Authorization", f"Bearer {token}")
    with urlopen(request, timeout=30) as response:
        pr = json.load(response)
    return {
        "title": pr["title"], "state": pr["state"].upper(), "author": pr["user"],
        "headRefName": pr["head"]["ref"], "headRefOid": pr["head"]["sha"],
        "baseRefName": pr["base"]["ref"], "baseRefOid": pr["base"]["sha"],
        "isCrossRepository": not pr["head"]["repo"] or pr["head"]["repo"]["id"] != pr["base"]["repo"]["id"],
    }


def section(unchanged, **groups):
    """Build a check section; any added, removed or changed item needs review."""
    status = "REVIEW_REQUIRED" if any(groups.values()) else "PASS"
    return {"status": status, **groups, "unchanged": unchanged}


def report_section(label, result, describe=lambda item: item["path"]):
    if result["status"] == "PASS":
        eprint(f"  ✅ {label}: PASS — {result['unchanged']} unchanged")
        return
    eprint(f"  🔍 {label}: REVIEW_REQUIRED")
    for group in GROUPS:
        if items := result.get(group):
            eprint(f"     {group.capitalize()} ({len(items)}):")
            for item in items:
                eprint(f"       {MARKS[group]} {describe(item)}")
    eprint(f"     Unchanged: {result['unchanged']}")


def save_diff(directory, name, text):
    """Keep a reviewer-friendly copy of one diff beside raw-results.json."""
    directory = Path(directory)
    directory.mkdir(parents=True, exist_ok=True)
    (directory / name.replace("/", "_").replace("\\", "_")).write_text(text)
