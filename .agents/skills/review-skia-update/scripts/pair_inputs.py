"""Resolve and verify the pinned dotnet/skia + dotnet/SkiaSharp sync pair."""
import json
import re

from common import (SHA, SYNC_BRANCH, TRUSTED_BASE, UPSTREAM_REF, eprint, git, git_ok,
                    git_progress, public_pr)

SKIA_ORIGIN = "https://github.com/dotnet/skia.git"
SKIA_UPSTREAM = "https://github.com/google/skia.git"


def ensure_remote(root, name, url):
    if not git_ok(["remote", "get-url", name], root):
        eprint(f"▸ Adding remote '{name}' → {url}")
        git(["remote", "add", name, url], root)
    elif git(["remote", "get-url", name], root).strip() != url:
        eprint(f"▸ Updating remote '{name}' → {url}")
        git(["remote", "set-url", name, url], root)


def preflight(repo_root, skia_root):
    eprint("═══ Pre-flight ═══")
    if not (skia_root / ".git").exists():
        eprint("▸ Initialising the skia submodule (a first clone can take several minutes)...")
        git_progress(["submodule", "update", "--init", "--progress", "--filter=blob:none",
                      "externals/skia"], repo_root)
    ensure_remote(skia_root, "origin", SKIA_ORIGIN)
    for label, root in (("SkiaSharp", repo_root), ("skia submodule", skia_root)):
        if dirty := git(["status", "--porcelain"], root).splitlines():
            raise RuntimeError(f"{label} working tree is dirty ({root}); stash or clean it first:\n"
                               + "\n".join(f"    {line}" for line in dirty[:10]))
    eprint("   ✅ Working trees clean")


def upstream_pin(manifest):
    """Return ``(milestone, upstream ref, upstream commit)`` recorded for Skia in cgmanifest.json."""
    skia = [entry for entry in manifest["registrations"]
            if entry["component"].get("other", {}).get("name") == "skia"]
    if len(skia) != 1:
        raise ValueError("cgmanifest.json must register Skia exactly once")
    entry = skia[0]
    pin = (entry["component"]["other"].get("version"), entry.get("upstream_ref"),
           entry.get("upstream_merge_commit"))
    if not all(isinstance(value, str) for value in pin) or not (
            re.fullmatch(r"chrome/m[0-9]+", pin[0]) and UPSTREAM_REF.fullmatch(pin[1])
            and SHA.fullmatch(pin[2])):
        raise ValueError("cgmanifest.json needs a chrome/mNNN version, upstream_ref and "
                         f"upstream_merge_commit for Skia (releases before 4.156 are unsupported): {pin}")
    return pin


def manifest_at(repo_root, sha):
    return json.loads(git(["show", f"{sha}:cgmanifest.json"], repo_root))


def describe(label, pr):
    eprint(f"▸ {label}: {pr['title']}")
    eprint(f"   Head: {pr['headRefOid']} ({pr['headRefName']})")
    eprint(f"   Base: {pr['baseRefOid']} ({pr['baseRefName']})")


def resolve_pair(repo_root, skia_root, skia_number, companion_number, milestone,
                 skia_head, companion_head, *, local):
    """Return the verified revisions to review, or None when the requested heads are stale."""
    eprint("═══ Step 1 — Resolve the pair ═══")
    skia = public_pr("dotnet/skia", skia_number)
    companion = public_pr("dotnet/SkiaSharp", companion_number)
    describe(f"dotnet/skia#{skia_number}", skia)
    describe(f"dotnet/SkiaSharp#{companion_number}", companion)
    if (skia["headRefOid"], companion["headRefOid"]) != (skia_head, companion_head):
        return None
    if not local and (skia["state"], companion["state"]) != ("OPEN", "OPEN"):
        return None
    if not local and (skia["isCrossRepository"] or companion["isCrossRepository"]
                      or skia["headRefName"] != companion["headRefName"]
                      or not SYNC_BRANCH.fullmatch(skia["headRefName"])):
        raise RuntimeError("Not a same-repository Skia sync pair")
    if not (SHA.fullmatch(skia["baseRefOid"]) and SHA.fullmatch(companion["baseRefOid"])):
        raise RuntimeError("Invalid PR base SHA")
    if not TRUSTED_BASE.fullmatch(companion["baseRefName"]):
        raise RuntimeError("The generator must come from a trusted SkiaSharp base branch")
    companion_base, skia_base = companion["baseRefOid"], skia["baseRefOid"]

    eprint("▸ Fetching the SkiaSharp base and PR head...")
    git_progress(["fetch", "--no-recurse-submodules", "origin", "--", companion["baseRefName"],
                  f"refs/pull/{companion_number}/head"], repo_root)
    _, old_ref, old_upstream = upstream_pin(manifest_at(repo_root, companion_base))
    new_milestone, new_ref, new_upstream = upstream_pin(manifest_at(repo_root, companion_head))
    if new_milestone != f"chrome/m{milestone}":
        raise RuntimeError(f"Dispatched milestone m{milestone} does not match the companion "
                           f"manifest ({new_milestone})")
    eprint(f"   Upstream: {old_ref} @ {old_upstream} → {new_ref} @ {new_upstream}")

    eprint("▸ Fetching Skia upstream, base and PR head...")
    ensure_remote(skia_root, "upstream", SKIA_UPSTREAM)
    git_progress(["fetch", "--filter=blob:none", "upstream", *dict.fromkeys([old_ref, new_ref])], skia_root)
    git_progress(["fetch", "--filter=blob:none", "origin", "--", skia["baseRefName"],
                  f"refs/pull/{skia_number}/head"], skia_root)
    # Milestone branches can advance after a sync; the recorded commits are authoritative.
    for label, commit, ref in (("old", old_upstream, old_ref), ("new", new_upstream, new_ref)):
        if not git_ok(["cat-file", "-e", f"{commit}^{{commit}}"], skia_root):
            git_progress(["fetch", "--filter=blob:none", "--no-tags", "upstream", commit], skia_root)
        if not recorded_commit_belongs_to_upstream(skia_root, commit, f"upstream/{ref}"):
            raise RuntimeError(f"Recorded {label} upstream commit {commit} is not in upstream/{ref}; "
                               "the companion cgmanifest may record a fork commit")

    gitlink = git(["ls-tree", companion_head, "--", "externals/skia"], repo_root).strip()
    if gitlink != f"160000 commit {skia_head}\texternals/skia":
        raise RuntimeError("Companion PR does not pin the requested Skia head")

    return {
        "skia": skia, "oldUpstreamBranch": old_ref, "upstreamBranch": new_ref,
        "shas": {"prHead": skia_head, "base": skia_base, "upstream": new_upstream,
                 "companionHead": companion_head, "companionBase": companion_base,
                 "oldUpstream": old_upstream, "generator": companion_base},
    }


def recorded_commit_belongs_to_upstream(root, commit, upstream_ref):
    return git_ok(["merge-base", "--is-ancestor", commit, upstream_ref], root)
