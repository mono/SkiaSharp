#!/usr/bin/env python3
"""Backfill benchmark history on ``aw-data`` from retained ``Track - Benchmarks`` artifacts.

Use this when scheduled runs on ``main`` succeeded but their data was never persisted
(for example, when ``persist-aw-data.yml`` was broken). It never reruns benchmarks: it
downloads each run's persistence artifact and merges the measurements that run produced
into a local ``aw-data`` checkout. Review the result and open a PR against ``aw-data``.

For each successful scheduled run on ``main`` in the ``--since``/``--until`` window
(oldest first), the tool:

* downloads the run's ``aw-data`` artifact (``benchmarks/`` at the root), or the legacy
  ``agent`` artifact (``agent/benchmarks/``) uploaded before #6055, into ``--cache``;
* adds the points that run recorded (dates between the run's start and its last update)
  to the matching ``<OS>|<role>`` leg of ``benchmarks/index.json``. Points whose
  timestamp already exists are left untouched, so newer ``aw-data`` state wins;
* copies its ``raw/<UTC day>/<OS>-<role>/*-report-full.json`` reports. Files that already
  exist in the checkout are never overwritten; among backfilled runs the latest wins,
  matching normal persistence.

The index is written exactly as ``merge_summaries.py`` writes it (sorted, compact).
Rerunning with the same arguments is a no-op. Requires an authenticated ``gh`` CLI;
otherwise only the standard library is used.

Example:
    git worktree add ../aw-data-backfill origin/aw-data
    python3 scripts/infra/perf/benchmarks/backfill.py \\
        --data-dir ../aw-data-backfill --since 2026-11-17 --until 2026-12-15
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import pathlib
import re
import subprocess
import sys
import time
import zipfile

WORKFLOW = "track-benchmarks.yml"
ARTIFACT_ROOTS = {"aw-data": "benchmarks/", "agent": "agent/benchmarks/"}
RAW_PATH = re.compile(r"raw/\d{4}-\d{2}-\d{2}/[A-Za-z]+-[\w-]+/[\w.-]+-report-full\.json")
MAX_BLOB_BYTES = 100 * 1024 * 1024  # GitHub rejects larger files


def _log(msg: str) -> None:
    print(msg, file=sys.stderr, flush=True)


def gh_json(path: str, *fields: str) -> list:
    args = ["gh", "api", "-X", "GET", "--paginate", path]
    for field in fields:
        args += ["-f", field]
    out = subprocess.run(args, check=True, capture_output=True, text=True).stdout
    # --paginate concatenates JSON documents; decode them one after another.
    docs, decoder, pos = [], json.JSONDecoder(), 0
    while pos < len(out):
        if out[pos].isspace():
            pos += 1
            continue
        doc, pos = decoder.raw_decode(out, pos)
        docs.append(doc)
    return docs


def list_runs(repo: str, since: str, until: str) -> list[dict]:
    """Successful scheduled runs on ``main`` created within [since, until] (UTC days).

    Filtering by ``status`` server-side drops runs when combined with pagination, so the
    conclusion is filtered locally.
    """
    pages = gh_json(f"repos/{repo}/actions/workflows/{WORKFLOW}/runs",
                    "event=schedule", "branch=main", "per_page=100",
                    f"created={since}T00:00:00Z..{until}T23:59:59Z")
    runs = [r for page in pages for r in page["workflow_runs"]
            if r["conclusion"] == "success" and r["head_branch"] == "main"]
    return sorted({r["id"]: r for r in runs}.values(), key=lambda r: r["run_started_at"])


def download(repo: str, run_id: int, cache: pathlib.Path) -> pathlib.Path:
    target = cache / f"{run_id}.zip"
    if target.exists() and zipfile.is_zipfile(target):
        return target
    pages = gh_json(f"repos/{repo}/actions/runs/{run_id}/artifacts", "per_page=100")
    artifacts = {a["name"]: a for page in pages for a in page["artifacts"]
                 if a["name"] in ARTIFACT_ROOTS and not a["expired"]}
    if not artifacts:
        raise SystemExit(f"run {run_id}: no retained aw-data or agent artifact")
    artifact = artifacts.get("aw-data") or artifacts["agent"]
    partial = target.with_suffix(".part")
    for attempt in range(1, 5):
        with open(partial, "wb") as fh:
            result = subprocess.run(
                ["gh", "api", f"repos/{repo}/actions/artifacts/{artifact['id']}/zip"],
                stdout=fh, stderr=subprocess.PIPE, text=True)
        if result.returncode == 0 and zipfile.is_zipfile(partial):
            partial.replace(target)
            return target
        _log(f"  run {run_id}: download attempt {attempt} failed {result.stderr.strip()}")
        time.sleep(attempt * 5)
    raise SystemExit(f"run {run_id}: could not download artifact {artifact['id']}")


def read_artifact(path: pathlib.Path) -> tuple[dict, dict[str, bytes]]:
    """Return the artifact's benchmark index and its raw reports keyed by ``raw/...``."""
    with zipfile.ZipFile(path) as archive:
        names = archive.namelist()
        root = next((r for r in ARTIFACT_ROOTS.values() if r + "index.json" in names), None)
        if root is None:
            raise SystemExit(f"{path.name}: no benchmarks/index.json")
        index = json.loads(archive.read(root + "index.json"))
        raw = {}
        for name in names:
            relative = name[len(root):]
            if name.startswith(root + "raw/") and not name.endswith("/"):
                if not RAW_PATH.fullmatch(relative):
                    raise SystemExit(f"{path.name}: unexpected raw path {relative}")
                raw[relative] = archive.read(name)
    return index, raw


def merge_run(index: dict, artifact: dict, start: str, end: str) -> int:
    """Add the run's own points to ``index`` without replacing existing ones."""
    if artifact.get("schema") != index.get("schema"):
        raise SystemExit(f"schema mismatch: {artifact.get('schema')} vs {index.get('schema')}")
    added = 0
    for key, leg in artifact["legs"].items():
        new = [p for p in leg["days"] if start <= p["date"] <= end]
        if len(new) != 1:
            raise SystemExit(f"leg {key}: expected one point in {start}..{end}, found {len(new)}")
        target = index["legs"].setdefault(key, {k: v for k, v in leg.items() if k != "days"} | {"days": []})
        if any(p["date"] == new[0]["date"] for p in target["days"]):
            continue
        target["days"].append(new[0])
        target["days"].sort(key=lambda p: p["date"])
        target["updatedUtc"] = max(target.get("updatedUtc", ""), leg.get("updatedUtc", ""))
        added += 1
    index["generatedUtc"] = max(index.get("generatedUtc", ""), artifact.get("generatedUtc", ""))
    return added


def main(argv: list[str]) -> int:
    p = argparse.ArgumentParser(description=__doc__,
                                formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--data-dir", required=True, type=pathlib.Path,
                   help="Local aw-data checkout (contains benchmarks/index.json).")
    p.add_argument("--since", required=True, type=dt.date.fromisoformat,
                   help="First UTC day of runs to recover (YYYY-MM-DD).")
    p.add_argument("--until", required=True, type=dt.date.fromisoformat,
                   help="Last UTC day of runs to recover (YYYY-MM-DD).")
    p.add_argument("--repo", default="dotnet/SkiaSharp")
    p.add_argument("--cache", type=pathlib.Path, default=pathlib.Path(".backfill-cache"),
                   help="Where downloaded artifact ZIPs are kept between reruns.")
    args = p.parse_args(argv)

    index_path = args.data_dir / "benchmarks" / "index.json"
    index = json.loads(index_path.read_bytes())
    raw_root = args.data_dir / "benchmarks"
    args.cache.mkdir(parents=True, exist_ok=True)

    runs = list_runs(args.repo, args.since.isoformat(), args.until.isoformat())
    _log(f"{len(runs)} successful scheduled run(s) on main between {args.since} and {args.until}")
    points, raw = 0, {}
    for run in runs:
        artifact, reports = read_artifact(download(args.repo, run["id"], args.cache))
        added = merge_run(index, artifact, run["run_started_at"], run["updated_at"])
        raw.update(reports)  # later runs replace earlier ones for the same daily path
        points += added
        _log(f"  run {run['id']} ({run['run_started_at']}): +{added} point(s), {len(reports)} raw")

    written = 0
    for relative, content in raw.items():
        path = raw_root / relative
        if path.exists():
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content)
        written += 1

    if points:
        encoded = json.dumps(index, separators=(",", ":"), sort_keys=True).encode()
        if len(encoded) >= MAX_BLOB_BYTES:
            raise SystemExit(f"index.json would be {len(encoded):,} bytes, over GitHub's limit")
        index_path.write_bytes(encoded)
    print(f"Added {points} point(s) and {written} raw report(s) from {len(runs)} run(s).")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
