#!/usr/bin/env python3
"""Land a maintainer-authorized pair without an agent or an advisory review."""
import json
import os
import re
import subprocess
import sys
import tempfile
import time
from pathlib import Path

from common import SHA, git, gh_api as api
from sync_messages import (BOT_ID, COMMENT_MARKER, DATA_KEY, SHARP, SKIA, companion_link,
                           contents, number, pair, path_for, pr, published, require, stamp,
                           timestamp, validate_pair)

MERGE_TOOLS = Path(".agents/skills/merge-skia-update/scripts").resolve()
MANIFEST = "cgmanifest.json"
SKIA_URL = "https://github.com/dotnet/skia.git"


def authorize(env):
    event = json.loads(Path(env["GITHUB_EVENT_PATH"]).read_text())
    actor = env["GITHUB_ACTOR"]
    if env["GITHUB_EVENT_NAME"] == "issue_comment":
        comment = event["comment"]
        require(event["action"] == "created" and "pull_request" in event["issue"]
                and comment["body"] == "/skia-sync-merge"
                and comment["user"]["type"] == "User" and comment["user"]["login"] == actor,
                "Expected an exact merge command from a human on a PR")
        parent_number = event["issue"]["number"]
        approved_at = comment["created_at"]
    else:
        require(env["GITHUB_EVENT_NAME"] == "workflow_dispatch", "Unexpected landing event")
        parent_number = env["SKIASHARP_PR"]
    require(env["GITHUB_WORKFLOW_REF"] == f"{SHARP}/.github/workflows/skia-sync-merge.yml@refs/heads/main",
            "Landing must use the workflow from dotnet/SkiaSharp main")
    for login in {actor, env.get("GITHUB_TRIGGERING_ACTOR", actor)}:
        require(re.fullmatch(r"[a-zA-Z0-9-]+", login), "Unexpected GitHub actor")
        permission = api(f"repos/{SHARP}/collaborators/{login}/permission")["permission"]
        require(permission in {"write", "maintain", "admin"}, f"{login} cannot authorize landing")
    if env["GITHUB_EVENT_NAME"] == "workflow_dispatch":
        run = api(f'repos/{SHARP}/actions/runs/{number(env["GITHUB_RUN_ID"])}')
        approved_at = run["created_at"]
    return number(parent_number), timestamp(approved_at)


def commit(repo, sha):
    require(isinstance(sha, str) and SHA.fullmatch(sha), f"Invalid commit SHA: {sha!r}")
    return api(f"repos/{repo}/git/commits/{sha}")


def tree(sha):
    return {entry["path"]: (entry["mode"], entry["sha"])
            for entry in api(f"repos/{SHARP}/git/trees/{sha}")["tree"]}


def pin(sha):
    root = tree(commit(SHARP, sha)["tree"]["sha"])
    mode, externals = root["externals"]
    require(mode == "040000" and root[MANIFEST][0] == "100644", "Unexpected SkiaSharp tree layout")
    entries = tree(externals)
    mode, gitlink = entries["skia"]
    require(mode == "160000" and SHA.fullmatch(gitlink), "Expected an externals/skia gitlink")
    manifest = json.loads(contents(SHARP, MANIFEST, sha))
    registrations = [entry["component"]["git"] for entry in manifest["registrations"]
                     if entry["component"].get("git", {}).get("repositoryUrl") == SKIA_URL]
    require(len(registrations) == 1 and registrations[0]["commitHash"] == gitlink,
            "Component manifest and Skia gitlink disagree")
    return gitlink, registrations[0], manifest, root, entries


def verify_repin(head, original, native_head, merged):
    require([parent["sha"] for parent in commit(SHARP, head)["parents"]] == [original],
            "Repin is not a single commit on top of the original SkiaSharp head")
    old_link, _, old_manifest, old_root, old_entries = pin(original)
    new_link, registration, new_manifest, new_root, new_entries = pin(head)
    require(old_link == native_head and new_link == merged, "Repin gitlinks do not match the sync pair")
    registration["commitHash"] = native_head
    require(old_manifest == new_manifest
            and {k: v for k, v in old_root.items() if k not in {MANIFEST, "externals"}}
            == {k: v for k, v in new_root.items() if k not in {MANIFEST, "externals"}}
            and {k: v for k, v in old_entries.items() if k != "skia"}
            == {k: v for k, v in new_entries.items() if k != "skia"},
            "Repin changes more than the Skia gitlink and component hash")


def native_merge(native, head, expected_base=None):
    merged = native["merge_commit_sha"]
    result = commit(SKIA, merged)
    parents = [parent["sha"] for parent in result["parents"]]
    require(len(parents) == 2 and parents[1] == head
            and (expected_base is None or parents[0] == expected_base)
            and result["tree"]["sha"] == commit(SKIA, head)["tree"]["sha"],
            "Native merge must preserve the proposed head tree and two-parent ancestry")
    return merged, parents[0]


def snapshot(pull):
    return (pull["head"]["ref"], pull["head"]["sha"], pull["base"]["ref"], pull["base"]["sha"],
            pull["state"], pull["merged"], pull["merge_commit_sha"] if pull["merged"] else None)


def unchanged(repo, initial):
    current = pr(repo, initial["number"])
    require(snapshot(current) == snapshot(initial), f'{initial["html_url"]} changed during landing')
    return current


def checks(repo, pull):
    command = ["gh", "pr", "checks", str(pull["number"]), "--repo", repo, "--json", "name,bucket"]
    result = subprocess.run(command, capture_output=True, text=True)
    if result.stdout:
        rows = json.loads(result.stdout)
        blocking = [f'{row["name"]}: {row["bucket"]}' for row in rows
                    if row["bucket"] not in {"pass", "skipping"}]
        if result.returncode or not rows or blocking:
            detail = ", ".join(blocking) or result.stderr.strip() or "no checks reported"
            raise ValueError(f'{pull["html_url"]} checks are not green: {detail}')
    else:
        raise ValueError(f'{pull["html_url"]} checks are unavailable: {result.stderr.strip()}')
    unchanged(repo, pull)


def merge(repo, pull, message, method, guard):
    unchanged(repo, pull)
    if pull["draft"]:
        subprocess.run(["gh", "pr", "ready", str(pull["number"]), "--repo", repo], check=True)
    checks(repo, pull)
    readiness = json.loads(subprocess.check_output(
        ["gh", "pr", "view", str(pull["number"]), "--repo", repo,
         "--json", "mergeStateStatus,reviewDecision"], text=True))
    require(readiness["mergeStateStatus"] == "CLEAN"
            and readiness["reviewDecision"] not in {"REVIEW_REQUIRED", "CHANGES_REQUESTED"},
            f'{pull["html_url"]} is not ready under GitHub rules: '
            f'{readiness["mergeStateStatus"]}, {readiness["reviewDecision"] or "no review decision"}')
    guard()
    require(not unchanged(repo, pull)["draft"], f'{pull["html_url"]} is still a draft')
    result = api(f'repos/{repo}/pulls/{pull["number"]}/merge', "--method", "PUT",
                 data={"sha": pull["head"]["sha"], "merge_method": method,
                       "commit_title": message["subject"], "commit_message": message["body"]})
    require(result["merged"] and SHA.fullmatch(result["sha"]), f'{pull["html_url"]} was not merged')
    return result["sha"]


def release_branches(native, parent, native_base, *, resume):
    command = [
        "pwsh", "-NoProfile", "-File", str(MERGE_TOOLS / "Prepare-SkiaReleaseBranches.ps1"),
        "-SkiaSharpBaseBranch", parent["base"]["ref"], "-SkiaSharpHeadBranch", parent["head"]["ref"],
        "-SkiaBaseBranch", native["base"]["ref"], "-ExpectedSkiaSharpBaseSha", parent["base"]["sha"],
        "-ExpectedSkiaSharpHeadSha", parent["head"]["sha"], "-ExpectedSkiaBaseSha", native_base,
        "-VerifyPreserved" if resume else "-Push",
    ]
    subprocess.run(command, check=True)


def repin(native, parent, merged):
    branch, head = parent["head"]["ref"], parent["head"]["sha"]
    subprocess.run(["gh", "auth", "setup-git", "--hostname", "github.com"], check=True)
    with tempfile.TemporaryDirectory() as worktree:
        git(["init", "--quiet"], worktree)
        git(["remote", "add", "origin", f"https://github.com/{SHARP}.git"], worktree)
        git(["fetch", "--no-tags", "--depth=1", "origin", f"refs/heads/{branch}"], worktree)
        require(git(["rev-parse", "FETCH_HEAD"], worktree).strip() == head, "SkiaSharp branch advanced")
        git(["checkout", "--quiet", "-b", branch, head], worktree)
        path = git(["config", "--file", ".gitmodules", "--get", "submodule.externals/skia.path"],
                   worktree).strip()
        require(path == "externals/skia", "Unexpected native submodule configuration")
        git(["config", "submodule.externals/skia.url", SKIA_URL], worktree)
        git(["submodule", "update", "--init", "--checkout", "--depth=1", "--", "externals/skia"], worktree)
        git(["config", "user.name", "SkiaSharp Automation"], worktree)
        git(["config", "user.email", "41898282+github-actions[bot]@users.noreply.github.com"], worktree)
        subprocess.run([
            "pwsh", "-NoProfile", "-File", str(MERGE_TOOLS / "Update-SkiaSharpSkiaCommit.ps1"),
            "-SkiaSharpBranch", branch, "-SkiaBranch", native["base"]["ref"],
            "-ExpectedSkiaSharpSha", head, "-ExpectedSkiaMergeSha", merged, "-Push",
        ], cwd=worktree, check=True)
        return git(["rev-parse", "HEAD"], worktree).strip()


def summary(text):
    print(text, flush=True)
    if path := os.environ.get("GITHUB_STEP_SUMMARY"):
        with Path(path).open("a") as out:
            out.write(text + "\n\n")


def verify_ci(sha):
    for attempt in range(12):
        pages = api(f"repos/{SHARP}/commits/{sha}/check-runs?per_page=100", "--paginate", "--slurp")
        for page in pages:
            for check in page["check_runs"]:
                if ((check.get("app") or {}).get("slug") == "azure-pipelines"
                        and check["name"].startswith("dotnet-SkiaSharp")):
                    return check["details_url"]
        if attempt != 11:
            time.sleep(20)
    raise ValueError(f"SkiaSharp is merged at {sha}, but its base-branch CI has not appeared; rerun to recheck")


def published_messages(revisions, approved_at):
    data = api(f"repos/{SHARP}/git/ref/heads/aw-data")["object"]["sha"]
    try:
        record = json.loads(contents(SHARP, f"{DATA_KEY}/{path_for(revisions)}", data))
        drafts, published_at = published(record, revisions)
    except subprocess.CalledProcessError as error:
        raise ValueError("No merge messages for the exact pair, or the published record is unavailable. "
                         "Check the message workflow and its publisher; landing has not started.") from error
    require(timestamp(published_at) <= approved_at,
            "The exact messages were published after this approval; issue a new merge command or dispatch")
    attestation = stamp(revisions, drafts, published_at)
    endpoint = f'repos/{SHARP}/issues/{revisions["skiasharp_pr"]}/comments'
    require(any(comment["user"]["id"] == BOT_ID and comment["body"].startswith(COMMENT_MARKER)
                and attestation in comment["body"].splitlines()
                for page in api(endpoint, "--paginate", "--slurp") for comment in page),
            "The exact messages are not present in the trusted Skia sync comment")
    return drafts, data


def land(parent_number, approved_at):
    parent = pr(SHARP, parent_number)
    native = pr(SKIA, companion_link(parent, SKIA))
    validate_pair(native, parent)
    require(all(pull["state"] == "open" or pull["merged"] for pull in (native, parent)),
            "A sync PR was closed without merging")
    require(not parent["merged"] or native["merged"], "SkiaSharp merged before its native PR")

    head, current = native["head"]["sha"], parent["head"]["sha"]
    merged, base = native_merge(native, head) if native["merged"] else (None, native["base"]["sha"])
    link, *_ = pin(current)
    original = current
    if merged and link == merged:
        parents = commit(SHARP, current)["parents"]
        require(len(parents) == 1, "Cannot identify the original SkiaSharp revision")
        original = parents[0]["sha"]
        verify_repin(current, original, head, merged)
    else:
        require(link == head, "SkiaSharp does not pin the expected native revision")
    if parent["merged"]:
        landed = parent["merge_commit_sha"]
        require(pin(landed)[0] == merged, "Merged SkiaSharp pin differs from the native merge")
        summary(f"Already landed: `{merged}` (Skia), `{landed}` (SkiaSharp). CI: {verify_ci(landed)}")
        return

    revisions = pair(native["number"], parent_number, head, original)
    drafts, data = published_messages(revisions, approved_at)
    summary(f"Authorized Skia `{head}` and SkiaSharp `{original}`; merge messages from `aw-data` at `{data}`.")
    checks(SHARP, parent)
    if not merged:
        checks(SKIA, native)
        comparison = api(f"repos/{SKIA}/compare/{base}...{head}?per_page=1")
        require(comparison["merge_base_commit"]["sha"] == base,
                "Native head does not contain its current base; resync before landing")
    unchanged(SKIA, native)
    unchanged(SHARP, parent)
    release_branches(native, parent, base, resume=merged is not None)

    if not merged:
        merged = merge(SKIA, native, drafts["skia"], "merge", lambda: unchanged(SHARP, parent))
        summary(f"Skia merge recorded at `{merged}`.")
        expected_native_base = base
        expected_native_branch = native["base"]["ref"]
        native = pr(SKIA, native["number"])
        validate_pair(native, parent)
        require(native["merged"] and native["head"]["sha"] == head and native["base"]["ref"] == expected_native_branch
                and native_merge(native, head, expected_native_base)[0] == merged,
                "Native merge result changed; refusing to repin")

    if current == original:
        unchanged(SKIA, native)
        unchanged(SHARP, parent)
        current = repin(native, parent, merged)
        summary(f"Repinned SkiaSharp to the native merge in `{current}`.")
        repinned = pr(SHARP, parent_number)
        require(snapshot(repinned) == (parent["head"]["ref"], current, parent["base"]["ref"],
                                       parent["base"]["sha"], "open", False, None),
                "SkiaSharp changed during repin")
        verify_repin(current, original, head, merged)
        parent = repinned
    validate_pair(native, parent)
    landed = merge(SHARP, parent, drafts["skiasharp"], "squash", lambda: unchanged(SKIA, native))
    summary(f"SkiaSharp squash recorded at `{landed}`.")
    actual = pr(SHARP, parent_number)
    require(actual["merged"] and actual["merge_commit_sha"] == landed
            and actual["head"]["sha"] == current and actual["base"]["ref"] == parent["base"]["ref"]
            and pin(landed)[0] == merged,
            "Merged SkiaSharp does not point to the verified native merge")
    summary(f"Verified both landings. SkiaSharp base-branch CI: {verify_ci(landed)}")


if __name__ == "__main__":
    try:
        authorized = authorize(os.environ)
        if sys.argv[1:] == ["--authorize-only"]:
            print(f"{os.environ['GITHUB_ACTOR']} may land SkiaSharp PR #{authorized[0]}.")
        else:
            require(not sys.argv[1:], "Usage: land_sync.py [--authorize-only]")
            land(*authorized)
    except (ValueError, KeyError, subprocess.CalledProcessError) as error:
        print(f"Skia sync landing stopped: {error}", file=sys.stderr)
        sys.exit(1)
