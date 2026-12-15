#!/usr/bin/env python3
"""Focused CI progress for one SkiaSharp PR, branch, commit or build.

Usage:
    ci-progress.py TARGET [--out-dir DIR] [--watch SECONDS] [--scan N]

TARGET syntax (unambiguous):
    5909 | #5909 | pr:5909          GitHub pull request in dotnet/SkiaSharp
    release/4.123.x | branch:NAME    branch name (anything not matched below)
    commit:SHA | <7-40 hex chars>    commit (a hex string with at least one letter)
    build:ID | <AzDO build URL>      Azure DevOps build in dnceng/internal or dnceng-public/public

It reuses the ci-status pipeline registry and auth: Public (dnceng-public/public 345),
Package/Build (dnceng/internal 1642) and Tests (dnceng/internal 1630). Tests are resolved
to the run whose pipeline resource is the exact Package run; they are never taken as
"latest on the same branch". Every unit records how it was associated, and missing or
failed lookups stay explicit. Read-only: never queues, cancels or changes anything.
"""

from __future__ import annotations

import argparse
import html
import importlib.util
import json
import os
import re
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

SCRIPTS_DIR = Path(__file__).resolve().parent
REPO = "dotnet/SkiaSharp"


def _load_ci_status():
    spec = importlib.util.spec_from_file_location("ci_status", SCRIPTS_DIR / "ci-status.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


ci_status = _load_ci_status()

PUBLIC = ci_status.PUBLIC_PIPELINES[0]
PACKAGE, TESTS = ci_status.INTERNAL_PIPELINES
TESTS_RESOURCE_ALIAS = "SkiaSharp"  # scripts/azure-pipelines-tests.yml resources.pipelines

UNIT_LABELS = {"public": "Public", "package": "Package / Build", "tests": "Tests"}

# --------------------------------------------------------------------------- target parsing

_BUILD_URL = re.compile(r"dev\.azure\.com/([^/]+)/([^/]+)/_build/results\?[^ ]*?buildId=(\d+)", re.I)


def parse_target(text: str) -> dict:
    """Classify a user target. Bare integers are PRs; use build:ID for builds."""
    t = text.strip()
    m = _BUILD_URL.search(t)
    if m:
        return {"kind": "build", "value": int(m.group(3)), "org": m.group(1)}
    m = re.fullmatch(r"(?:pr:|#)?(\d+)", t, re.I)
    if m:
        return {"kind": "pr", "value": int(m.group(1))}
    m = re.fullmatch(r"build:(\d+)", t, re.I)
    if m:
        return {"kind": "build", "value": int(m.group(1)), "org": None}
    m = re.fullmatch(r"commit:([0-9a-f]{7,40})", t, re.I)
    if m:
        return {"kind": "commit", "value": m.group(1).lower()}
    if re.fullmatch(r"[0-9a-f]{7,40}", t, re.I) and re.search(r"[a-f]", t, re.I):
        return {"kind": "commit", "value": t.lower()}
    m = re.fullmatch(r"branch:(.+)", t, re.I)
    branch = m.group(1) if m else t
    branch = re.sub(r"^(refs/heads/|origin/)", "", branch)
    if not branch or " " in branch:
        raise ValueError(f"Unrecognized target: {text!r}")
    return {"kind": "branch", "value": branch}


# --------------------------------------------------------------------------- state model

def classify(state: str | None, result: str | None) -> str:
    """Map an AzDO build/record state+result to a dashboard state.

    skipped, canceled and unknown are deliberately distinct from success.
    """
    state = (state or "").lower()
    result = (result or "").lower()
    if state in ("inprogress", "cancelling"):
        return "running"
    if state in ("pending", "notstarted", "postponed", ""):
        return "pending" if not result else _result_state(result)
    return _result_state(result)


def _result_state(result: str) -> str:
    return {
        "succeeded": "success",
        "succeededwithissues": "warning",
        "partiallysucceeded": "warning",
        "failed": "failed",
        "canceled": "canceled",
        "abandoned": "canceled",
        "skipped": "skipped",
    }.get(result, "unknown")


STATES = ["success", "warning", "failed", "canceled", "skipped", "running", "pending", "unknown"]
DONE = {"success", "warning", "failed", "canceled", "skipped"}


def _counts(states: list[str]) -> dict:
    counts = {s: 0 for s in STATES}
    for s in states:
        counts[s] += 1
    total = len(states)
    done = sum(counts[s] for s in DONE)
    counts["total"] = total
    counts["done"] = done
    counts["percent"] = round(done * 100 / total, 1) if total else None
    return counts


def summarize_timeline(records: list[dict]) -> dict:
    """Group a build timeline into stages -> jobs with completion counts."""
    by_id = {r["id"]: r for r in records}
    stages = {r["id"]: r for r in records if r.get("type") == "Stage"}

    def stage_of(rec):
        seen = 0
        while rec and seen < 10:
            if rec.get("type") == "Stage":
                return rec["id"]
            rec = by_id.get(rec.get("parentId"))
            seen += 1
        return None

    tasks_by_job: dict[str, list[str]] = {}
    task_issues: dict[str, list[str]] = {}
    for r in records:
        if r.get("type") == "Task":
            tasks_by_job.setdefault(r.get("parentId"), []).append(classify(r.get("state"), r.get("result")))
            task_issues.setdefault(r.get("parentId"), []).extend(
                i.get("message", "") for i in (r.get("issues") or []) if i.get("type") == "error")

    grouped: dict[str | None, list[dict]] = {}
    for r in records:
        if r.get("type") != "Job":
            continue
        tasks = _counts(tasks_by_job.get(r["id"], []))
        grouped.setdefault(stage_of(r), []).append({
            "name": r.get("name"),
            "state": classify(r.get("state"), r.get("result")),
            "order": r.get("order") or 0,
            "tasks": {"done": tasks["done"], "total": tasks["total"], "failed": tasks["failed"]},
            "startTime": r.get("startTime"),
            "finishTime": r.get("finishTime"),
            "issues": list(dict.fromkeys(m[:300] for m in [
                *(i.get("message", "") for i in (r.get("issues") or []) if i.get("type") == "error"),
                *task_issues.get(r["id"], [])] if m))[:3],
        })

    out_stages = []
    ordered = sorted(stages.values(), key=lambda s: s.get("order") or 0)
    if None in grouped:  # jobs in a stageless (single-stage) pipeline
        ordered.append({"id": None, "name": "Jobs", "state": None, "result": None})
    for s in ordered:
        jobs = sorted(grouped.get(s["id"], []), key=lambda j: (j["order"], j["name"] or ""))
        state = classify(s.get("state"), s.get("result")) if s["id"] else _rollup([j["state"] for j in jobs])
        out_stages.append({
            "name": s.get("name"),
            "state": state,
            "jobs": jobs,
            "counts": _counts([j["state"] for j in jobs]),
            "expanded": bool(jobs),
        })

    all_jobs = [j["state"] for s in out_stages for j in s["jobs"]]
    all_tasks = [c for v in tasks_by_job.values() for c in v]
    return {
        "stages": out_stages,
        "jobs": _counts(all_jobs),
        "tasks": _counts(all_tasks),
        "stageCounts": _counts([s["state"] for s in out_stages]),
        "unexpandedStages": sum(1 for s in out_stages if not s["expanded"] and s["state"] in ("pending", "running")),
    }


def _rollup(states: list[str]) -> str:
    for s in ("failed", "running", "pending", "warning", "canceled", "unknown"):
        if s in states:
            return s
    if states and all(s == "skipped" for s in states):
        return "skipped"
    return "success" if states else "unknown"


# --------------------------------------------------------------------------- AzDO access

class LookupError_(Exception):
    pass


def _get(url: str, org: str) -> dict:
    """GET JSON; dnceng-public is anonymous-readable, dnceng needs the az token."""
    attempts = [False, True] if "dnceng-public" in org else [True]
    last = None
    for use_token in attempts:
        req = urllib.request.Request(url)
        if use_token:
            token = ci_status._get_token()
            if not token:
                raise LookupError_("no Azure DevOps token (run `az login`)")
            req.add_header("Authorization", f"Bearer {token}")
        try:
            with urllib.request.urlopen(req, timeout=30) as resp:
                body = resp.read()
            if body.lstrip()[:1] != b"{":
                raise LookupError_("non-JSON response (sign-in page?)")
            return json.loads(body)
        except urllib.error.HTTPError as e:
            last = LookupError_(f"HTTP {e.code} for {url}")
        except (urllib.error.URLError, TimeoutError, LookupError_) as e:
            last = LookupError_(f"{e} for {url}")
    raise last


def _api(pipe: dict, path: str, **query) -> dict:
    q = {"api-version": "7.1", **{k.replace("_", "$", 1) if k.startswith("_") else k: v for k, v in query.items()}}
    url = f"{pipe['org'].rstrip('/')}/{pipe['project']}/_apis/{path}?{urllib.parse.urlencode(q)}"
    return _get(url, pipe["org"])


def list_builds(pipe: dict, top: int = 50, branch: str | None = None) -> list[dict]:
    query = {"definitions": pipe["id"], "queryOrder": "queueTimeDescending", "_top": top}
    if branch:
        query["branchName"] = branch
    return _api(pipe, "build/builds", **query).get("value", [])


def get_build(pipe: dict, build_id: int) -> dict:
    return _api(pipe, f"build/builds/{build_id}")


def definition_status(pipe: dict) -> str | None:
    try:
        return _api(pipe, f"build/definitions/{pipe['id']}").get("queueStatus")
    except LookupError_:
        return None


def tests_resource_run(build_id: int) -> int | None:
    """Return the Package run id consumed by a Tests run (exact pipeline resource)."""
    run = _api(TESTS, f"pipelines/{TESTS['id']}/runs/{build_id}")
    res = (run.get("resources") or {}).get("pipelines") or {}
    pipe = (res.get(TESTS_RESOURCE_ALIAS) or {}).get("pipeline") or {}
    return pipe.get("id")


def _build_view(pipe: dict, b: dict) -> dict:
    return {
        "id": b["id"],
        "number": b.get("buildNumber"),
        "url": ci_status.build_url(b["id"], pipe["org"], pipe["project"]),
        "status": b.get("status"),
        "result": b.get("result"),
        "state": classify(b.get("status"), b.get("result")),
        "reason": b.get("reason"),
        "sourceBranch": b.get("sourceBranch"),
        "sourceVersion": b.get("sourceVersion"),
        "queueTime": b.get("queueTime"),
        "startTime": b.get("startTime"),
        "finishTime": b.get("finishTime"),
        "triggerInfo": {k: v for k, v in (b.get("triggerInfo") or {}).items()
                         if k in ("pr.number", "pr.sourceSha", "pr.sourceBranch", "ci.sourceSha")},
    }


def _unit(key: str, pipe: dict) -> dict:
    return {
        "key": key,
        "label": UNIT_LABELS[key],
        "pipeline": {"name": pipe["name"], "id": pipe["id"], "org": pipe["org"], "project": pipe["project"],
                     "url": f"{pipe['org'].rstrip('/')}/{pipe['project']}/_build?definitionId={pipe['id']}"},
        "lookup": {"status": "missing", "detail": "", "evidence": []},
        "build": None,
        "current": None,
        "progress": None,
    }


def _found(unit: dict, pipe: dict, b: dict, evidence: list[str], current: bool | None = True):
    unit["build"] = _build_view(pipe, b)
    unit["lookup"] = {"status": "found", "detail": "", "evidence": evidence}
    unit["current"] = current


def _error(unit: dict, exc: Exception):
    unit["lookup"] = {"status": "error", "detail": str(exc), "evidence": unit["lookup"]["evidence"]}


# --------------------------------------------------------------------------- association

def public_for_pr(builds: list[dict], pr: int, head_sha: str | None) -> tuple[dict | None, bool | None, list[str]]:
    """Pick the newest public run triggered for this PR; flag whether it built the current head."""
    for b in builds:
        info = b.get("triggerInfo") or {}
        if str(info.get("pr.number")) != str(pr):
            continue
        built = info.get("pr.sourceSha")
        current = (built == head_sha) if head_sha and built else None
        ev = [f"triggerInfo pr.number={pr} on {b.get('sourceBranch')}",
              f"built PR head {(built or '?')[:12]}" + ("" if current else f" (current head {(head_sha or '?')[:12]})")]
        return b, current, ev
    return None, None, []


def builds_for_commit(builds: list[dict], sha: str) -> list[dict]:
    """Builds whose source (or PR head) is this commit. Accepts abbreviated SHAs."""
    sha = sha.lower()
    out = []
    for b in builds:
        info = b.get("triggerInfo") or {}
        cands = [b.get("sourceVersion"), info.get("pr.sourceSha"), info.get("ci.sourceSha")]
        if any(c and c.lower().startswith(sha) for c in cands):
            out.append(b)
    return out


def find_tests_for_package(package: dict, scan: int) -> tuple[dict | None, list[str]]:
    """Find the Tests run whose pipeline resource is exactly this Package run."""
    checked = 0
    seen = set()
    branch_builds = list_builds(TESTS, top=10, branch=package.get("sourceBranch"))
    recent = list_builds(TESTS, top=scan)
    queued = package.get("queueTime") or ""
    for b in branch_builds + recent:
        if b["id"] in seen or (b.get("queueTime") or "") < queued:
            continue
        seen.add(b["id"])
        checked += 1
        if tests_resource_run(b["id"]) == package["id"]:
            return b, [f"pipeline resource '{TESTS_RESOURCE_ALIAS}' = package run {package['id']}",
                       f"checked {checked} Tests run(s)"]
    return None, [f"no Tests run consumes package {package['id']} yet ({checked} candidate(s) queued after it; "
                  f"scanned {len(branch_builds)} on branch + {len(recent)} recent)"]


def tests_not_found(package_view: dict | None, detail: str) -> dict:
    """Lookup state when no Tests run consumes the package: 'waiting' while the package is unfinished."""
    if package_view and package_view.get("state") in ("running", "pending"):
        return {"status": "waiting", "evidence": [detail],
                "detail": f"waiting for package {package_view.get('number')} to finish; Tests is triggered by it"}
    return {"status": "missing", "detail": detail, "evidence": []}


def package_for_tests(tests_build_id: int) -> int | None:
    return tests_resource_run(tests_build_id)


# --------------------------------------------------------------------------- resolution

def _gh_json(args: list[str]):
    r = subprocess.run(["gh"] + args, capture_output=True, text=True, timeout=60)
    if r.returncode != 0:
        raise LookupError_(r.stderr.strip() or f"gh {' '.join(args)} failed")
    return json.loads(r.stdout)


def resolve(target: dict, scan: int) -> dict:
    units = {k: _unit(k, p) for k, p in (("public", PUBLIC), ("package", PACKAGE), ("tests", TESTS))}
    info: dict = {"kind": target["kind"], "input": target["value"]}
    notes: list[str] = []

    status = definition_status(PUBLIC)
    units["public"]["pipeline"]["queueStatus"] = status
    if status and status != "enabled":
        notes.append(f"Public pipeline {PUBLIC['id']} queue status is '{status}'; new public runs will not start.")

    kind = target["kind"]
    package = None

    if kind == "pr":
        n = target["value"]
        try:
            pr = _gh_json(["pr", "view", str(n), "--repo", REPO, "--json",
                           "number,title,state,url,headRefName,headRefOid,baseRefName,mergeCommit,isDraft"])
        except LookupError_ as e:
            raise SystemExit(f"Cannot read PR #{n}: {e}")
        head = pr["headRefOid"]
        merge = (pr.get("mergeCommit") or {}).get("oid")
        info.update({"display": f"PR #{n}: {pr['title']}", "url": pr["url"], "state": pr["state"],
                     "headRef": pr["headRefName"], "headSha": head, "baseRef": pr["baseRefName"],
                     "mergeSha": merge})
        try:
            b, current, ev = public_for_pr(list_builds(PUBLIC, top=20, branch=f"refs/pull/{n}/merge"), n, head)
            if b:
                _found(units["public"], PUBLIC, b, ev, current)
            else:
                units["public"]["lookup"]["detail"] = f"no public run for refs/pull/{n}/merge"
        except LookupError_ as e:
            _error(units["public"], e)
        try:
            shas = [s for s in (head, merge) if s]
            recent = list_builds(PACKAGE, top=scan)
            matches = [b for s in shas for b in builds_for_commit(recent, s)]
            if matches:
                package = matches[0]
                via = "PR head" if package.get("sourceVersion") == head else "PR merge commit"
                _found(units["package"], PACKAGE, package,
                       [f"sourceVersion {package['sourceVersion'][:12]} = {via} (branch {package.get('sourceBranch')})"])
            else:
                units["package"]["lookup"]["detail"] = (
                    f"no Package run among the {scan} most recent builds the PR head {head[:12]}"
                    + (f" or merge {merge[:12]}" if merge else ""))
        except LookupError_ as e:
            _error(units["package"], e)

    elif kind == "branch":
        ref = f"refs/heads/{target['value']}"
        info.update({"display": f"Branch {target['value']}", "branch": target["value"]})
        for key, pipe in (("public", PUBLIC), ("package", PACKAGE)):
            try:
                builds = list_builds(pipe, top=1, branch=ref)
                if builds:
                    _found(units[key], pipe, builds[0], [f"latest run on {ref}"])
                    if key == "package":
                        package = builds[0]
                else:
                    units[key]["lookup"]["detail"] = f"no runs on {ref}"
            except LookupError_ as e:
                _error(units[key], e)
        pub, pkg = units["public"]["build"], units["package"]["build"]
        if pub and pkg and pub["sourceVersion"] != pkg["sourceVersion"]:
            units["public"]["current"] = False
            units["public"]["lookup"]["evidence"].append(
                f"built {pub['sourceVersion'][:12]}, Package built {pkg['sourceVersion'][:12]}")

    elif kind == "commit":
        sha = target["value"]
        info.update({"display": f"Commit {sha[:12]}", "commit": sha})
        for key, pipe in (("public", PUBLIC), ("package", PACKAGE)):
            try:
                matches = builds_for_commit(list_builds(pipe, top=scan), sha)
                if matches:
                    _found(units[key], pipe, matches[0], [f"source/PR head matches {sha[:12]} (newest of {len(matches)})"])
                    if key == "package":
                        package = matches[0]
                else:
                    units[key]["lookup"]["detail"] = f"no run for {sha[:12]} among the {scan} most recent"
            except LookupError_ as e:
                _error(units[key], e)

    elif kind == "build":
        bid = target["value"]
        info.update({"display": f"Build {bid}"})
        found = None
        order = [PUBLIC, PACKAGE, TESTS] if (target.get("org") or "").lower() == "dnceng-public" else [PACKAGE, TESTS, PUBLIC]
        for pipe in order:
            try:
                b = get_build(pipe, bid)
            except LookupError_:
                continue
            if b.get("definition", {}).get("id") == pipe["id"]:
                found = (pipe, b)
                break
        if not found:
            raise SystemExit(f"Build {bid} is not a run of pipelines {PUBLIC['id']}, {PACKAGE['id']} or {TESTS['id']}.")
        pipe, b = found
        key = {PUBLIC["id"]: "public", PACKAGE["id"]: "package", TESTS["id"]: "tests"}[pipe["id"]]
        _found(units[key], pipe, b, [f"requested build {bid}"])
        info["commit"] = b.get("sourceVersion")
        info["branch"] = re.sub(r"^refs/heads/", "", b.get("sourceBranch") or "")
        if key == "package":
            package = b
        elif key == "tests":
            try:
                pid = package_for_tests(bid)
                if pid:
                    package = get_build(PACKAGE, pid)
                    _found(units["package"], PACKAGE, package, [f"Tests {bid} pipeline resource = package run {pid}"])
                else:
                    units["package"]["lookup"]["detail"] = f"Tests {bid} has no '{TESTS_RESOURCE_ALIAS}' pipeline resource"
            except LookupError_ as e:
                _error(units["package"], e)
        if key != "public":
            sha = b.get("sourceVersion") or ""
            try:
                matches = builds_for_commit(list_builds(PUBLIC, top=scan), sha) if sha else []
                if matches:
                    _found(units["public"], PUBLIC, matches[0], [f"source/PR head matches {sha[:12]}"])
                else:
                    units["public"]["lookup"]["detail"] = f"no public run for {sha[:12]} among the {scan} most recent"
            except LookupError_ as e:
                _error(units["public"], e)
        else:
            notes.append("Public build requested directly; internal units are not inferred from it.")
            units["package"]["lookup"]["detail"] = units["tests"]["lookup"]["detail"] = "not inferred for a public build"
            units["package"]["lookup"]["status"] = units["tests"]["lookup"]["status"] = "skipped"

    # Tests: exact resource of the Package run.
    if package and units["tests"]["build"] is None:
        try:
            t, ev = find_tests_for_package(package, scan)
            if t:
                _found(units["tests"], TESTS, t, ev)
            else:
                units["tests"]["lookup"] = tests_not_found(units["package"]["build"], ev[0])
        except LookupError_ as e:
            _error(units["tests"], e)
    elif not package and units["tests"]["lookup"]["status"] == "missing" and not units["tests"]["build"]:
        units["tests"]["lookup"]["detail"] = "no Package run resolved, so no consuming Tests run can be identified"

    # Timelines.
    for unit in units.values():
        b = unit["build"]
        if not b:
            continue
        pipe = {"public": PUBLIC, "package": PACKAGE, "tests": TESTS}[unit["key"]]
        try:
            unit["progress"] = summarize_timeline(_api(pipe, f"build/builds/{b['id']}/timeline").get("records") or [])
        except LookupError_ as e:
            unit["progress"] = None
            unit["lookup"]["evidence"].append(f"timeline unavailable: {e}")

    return {
        "schema": "ci-progress/1",
        "generatedAt": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "target": info,
        "units": list(units.values()),
        "notes": notes,
    }


# --------------------------------------------------------------------------- output

def slug(target: dict) -> str:
    return re.sub(r"[^A-Za-z0-9._-]+", "-", f"{target['kind']}-{target['value']}").strip("-")


def render_html(report: dict, refresh: int | None) -> str:
    template = (SCRIPTS_DIR / "progress-viewer.html").read_text(encoding="utf-8")
    data = json.dumps(report, ensure_ascii=False).replace("</", "<\\/")
    meta = f'<meta http-equiv="refresh" content="{refresh}">' if refresh else ""
    title = html.escape(f"CI progress — {report['target'].get('display', '')}")
    return (template.replace("<!--REFRESH-->", meta)
                    .replace("<title>CI progress</title>", f"<title>{title}</title>")
                    .replace("<!--INJECT_DATA_HERE-->", f"<script>const DATA = {data};</script>"))


def console(report: dict):
    t = report["target"]
    print(f"🎯 {t.get('display')}  ({report['generatedAt']})")
    icons = {"success": "✅", "warning": "⚠️", "failed": "❌", "canceled": "🚫", "skipped": "⏭️",
             "running": "🔵", "pending": "⏳", "unknown": "❓"}
    for u in report["units"]:
        b, lk = u["build"], u["lookup"]
        if not b:
            mark = {"waiting": "⏳", "error": "❓"}.get(lk["status"], "—")
            print(f"  {u['label']:<16} {mark:<3} {lk['status']}: {lk['detail']}")
            continue
        p = u["progress"] or {}
        jobs = p.get("jobs") or {}
        pct = f"{jobs.get('percent')}% jobs ({jobs.get('done')}/{jobs.get('total')})" if jobs.get("total") else "no jobs yet"
        stale = "  [not current]" if u["current"] is False else ""
        print(f"  {u['label']:<16} {icons[b['state']]}  {b['number']} {b['state']}, {pct}{stale}\n"
              f"  {'':<16}     {b['url']}")
    for n in report["notes"]:
        print(f"  ℹ️  {n}")


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("target", help="PR number, branch, commit:SHA or build:ID / build URL")
    ap.add_argument("--out-dir", default="output/ai/ci-progress", help="output directory (default: output/ai/ci-progress)")
    ap.add_argument("--scan", type=int, default=100, help="recent runs scanned per pipeline when matching commits/resources")
    ap.add_argument("--watch", type=int, default=0, metavar="SECONDS",
                    help="re-collect every SECONDS until all found runs complete; the HTML auto-reloads")
    args = ap.parse_args(argv)

    try:
        target = parse_target(args.target)
    except ValueError as e:
        ap.error(str(e))

    out = Path(args.out_dir)
    out.mkdir(parents=True, exist_ok=True)
    name = slug(target)
    while True:
        report = resolve(target, args.scan)
        (out / f"{name}.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
        running = any(u["build"] and u["build"]["state"] in ("running", "pending") for u in report["units"])
        (out / f"{name}.html").write_text(render_html(report, args.watch if args.watch and running else None),
                                             encoding="utf-8")
        console(report)
        print(f"📄 {(out / f'{name}.html').resolve()}")
        if not args.watch or not running:
            break
        time.sleep(args.watch)


if __name__ == "__main__":
    main()
