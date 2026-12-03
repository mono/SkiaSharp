"""Automatic fix evidence from the exact component commits Google shipped in fixed Chrome builds.

A CVE fixed in Chrome version V is closed automatically on a line only when:
1. Chromium Dash maps V to the exact component (Skia/ANGLE) commit that Chrome build shipped;
2. that build contains commits whose Bug:/Fixed: trailers or tracker URLs name the CVE's bug;
3. every such fix (grouped by Gerrit Change-Id), or an exact equivalent identified by
   Change-Id, a "cherry picked from commit" trailer or a matching stable patch-id, is an
   ancestor of the line's pin and has not been reverted there.
Anything else stays unresolved for human review.
"""
import json
import re
import subprocess
import urllib.request
from pathlib import Path

DASH = "https://chromiumdash.appspot.com/fetch_version?version="
SHA = re.compile(r"(?:[0-9a-f]{40}|[0-9a-f]{64})\Z")
TRAILER = re.compile(r"^[ \t]*(?:Bug|Bugs|Fixed|BUG)[ \t]*[:=][ \t]*(.+)$", re.M | re.I)
TRAILER_TOKEN = re.compile(r"^(?:[a-z][\w.-]*[:/])?(\d+)$", re.I)
TRACKER_URL = re.compile(
    r"(?:issues\.chromium\.org/issues/|issues\.skia\.org/issues/|issues\.angleproject\.org/issues/|"
    r"crbug\.com/(?:[a-z-]+/)?|bugs\.chromium\.org/p/[\w-]+/issues/detail\?id=|"
    r"(?:bugs|code)\.google\.com/p/chromium/issues/detail\?id=)(\d+)(?![\w])", re.I
)
CHANGE_ID = re.compile(r"^Change-Id:[ \t]*(I[0-9a-f]{40})[ \t]*$", re.M)
PICKED = re.compile(r"cherry picked from commit ([0-9a-f]{40})")
REVERTS = re.compile(r"This reverts commit ([0-9a-f]{40})")


def git(repo, *args, stdin=None):
    result = subprocess.run(["git", "-C", str(repo), *args], text=True, capture_output=True,
                            input=stdin, check=False)
    if result.returncode:
        raise RuntimeError(f"git {' '.join(args)}: {result.stderr.strip()}")
    return result.stdout.strip()


def ancestor(repo, commit, pin):
    result = subprocess.run(["git", "-C", str(repo), "merge-base", "--is-ancestor", commit, pin],
                            text=True, capture_output=True, check=False)
    if result.returncode not in (0, 1):
        raise RuntimeError(result.stderr.strip())
    return result.returncode == 0


def has_commit(repo, sha):
    return subprocess.run(["git", "-C", str(repo), "cat-file", "-e", f"{sha}^{{commit}}"],
                          capture_output=True, check=False).returncode == 0


def bug_ids_in_message(body):
    """Bug IDs from Bug:/Fixed: trailers and tracker URLs only, never hashes or free text."""
    ids = set(TRACKER_URL.findall(body))
    for value in TRAILER.findall(body):
        for token in re.split(r"[,;\s]+", value.strip()):
            match = TRAILER_TOKEN.fullmatch(token.strip("()[]."))
            if match:
                ids.add(match[1])
    return ids


class HistoryIndex:
    """Bug IDs, Change-Ids, cherry-pick sources and reverts of every fetched commit."""

    def __init__(self, repo, extra_tips=()):
        self.repo = repo
        self.bugs, self.change, self.picked, self.reverted_by, self._patch = {}, {}, {}, {}, {}
        self.by_change, self.picks_of, self.reverts = {}, {}, set()
        for entry in git(repo, "log", "--all", *extra_tips, "--format=%H%x1f%B%x1e").split("\x1e"):
            sha, _, body = entry.strip().partition("\x1f")
            if not sha:
                continue
            for number in bug_ids_in_message(body):
                self.bugs.setdefault(number, set()).add(sha)
            if match := CHANGE_ID.search(body):
                self.change[sha] = match[1]
                self.by_change.setdefault(match[1], set()).add(sha)
            if match := PICKED.search(body):
                self.picked[sha] = match[1]
                self.picks_of.setdefault(match[1], set()).add(sha)
            for reverted in REVERTS.findall(body):
                self.reverted_by.setdefault(reverted, set()).add(sha)
                self.reverts.add(sha)

    def equivalents(self, sha):
        """Commits sharing a Change-Id or cherry-pick source with sha (including sha)."""
        found = {sha} | self.by_change.get(self.change.get(sha), set()) | self.picks_of.get(sha, set())
        if sha in self.picked:
            source = self.picked[sha]
            found |= {source} | self.picks_of.get(source, set())
        return found

    def patch_id(self, sha):
        if sha not in self._patch:
            diff = git(self.repo, "show", "--format=", sha)
            self._patch[sha] = (git(self.repo, "patch-id", "--stable", stdin=diff + "\n").split() or [None])[0]
        return self._patch[sha]

    def related(self, a, b):
        """Exact-equivalence links that need no patch comparison."""
        return (a == b or self.picked.get(a) == b or self.picked.get(b) == a
                or (a in self.picked and self.picked.get(a) == self.picked.get(b))
                or (a in self.change and self.change.get(a) == self.change.get(b)))


def load_build_hashes(versions, key, cache_path, fetch=True):
    """Map exact Chrome versions to the component commit they shipped (Chromium Dash, cached)."""
    cache_path = Path(cache_path)
    cache = json.loads(cache_path.read_text()) if cache_path.exists() else {}
    changed = False
    for version in sorted(set(versions)):
        if version in cache or not fetch or not re.fullmatch(r"\d+(?:\.\d+){3}", version):
            continue
        try:
            with urllib.request.urlopen(DASH + version, timeout=30) as response:
                data = json.load(response)
            cache[version] = data.get("hashes") or {}
        except (OSError, ValueError):
            continue  # Transient failure: leave uncached so a later run retries.
        changed = True
    if changed:
        cache_path.parent.mkdir(parents=True, exist_ok=True)
        cache_path.write_text(json.dumps(cache, indent=1, sort_keys=True) + "\n")
    return {v: (cache.get(v) or {}).get(key) for v in versions}


def find_build_fixes(repo, index, bugs, build_hashes):
    """Return (groups, builds, note). groups = [[sha, ...]] of bug-tagged fixes in the fixed build."""
    builds = [{"version": v, "commit": h} for v, h in sorted(build_hashes.items())
              if h and SHA.fullmatch(h) and has_commit(repo, h)]
    if not build_hashes:
        return [], [], "No fixed Chrome version in NVD or Chrome Releases."
    if not builds:
        missing = sorted(h for h in build_hashes.values() if h)
        return [], [], ("Fixed Chrome build commit not fetched; fetch upstream chrome/* branches." if missing
                        else "Chromium Dash has no component commit for the fixed Chrome version.")
    tagged = set().union(*(index.bugs.get(b, set()) for b in bugs)) if bugs else set()
    def effective_in(commit, build):
        return ancestor(repo, commit, build) and not any(
            ancestor(repo, revert, build) for revert in index.reverted_by.get(commit, ()))
    shipped = sorted(c for c in tagged - index.reverts
                     if any(effective_in(c, b["commit"]) for b in builds))
    if not shipped:
        return [], builds, "No commit tagged with the CVE bug ID is in the fixed Chrome build."
    groups = []
    for sha in shipped:
        group = next((g for g in groups if any(index.related(sha, other) for other in g)), None)
        if group is None:
            groups.append([sha])
        else:
            group.append(sha)
    return groups, builds, None


def line_fix(repo, index, group, candidates, pin):
    """An ancestor of the pin that is exactly equivalent to the shipped fix group, not reverted.

    candidates: bug-tagged commits; Change-Id/cherry-pick equivalents are added here.
    """
    candidates = set(candidates).union(*(index.equivalents(g) for g in group)) - index.reverts
    def usable(sha):
        return ancestor(repo, sha, pin) and not any(
            ancestor(repo, revert, pin) for revert in index.reverted_by.get(sha, ()))
    for sha in [*group, *sorted(candidates - set(group))]:
        if any(index.related(sha, g) for g in group) and usable(sha):
            return sha
    patches = {index.patch_id(g) for g in group} - {None}
    for sha in sorted(candidates):
        if sha not in group and index.patch_id(sha) in patches and usable(sha):
            return sha
    return None
