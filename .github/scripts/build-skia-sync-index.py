#!/usr/bin/env python3
"""Import Skia reports and rebuild skia-sync/index.json and <skiaPR>/latest.json.

<skiaPR> is a dotnet/skia PR number. Its newest report by analysis time becomes
latest.json. An older replay never replaces a newer report for the same pair.
Unreadable archived reports are skipped individually.
"""
import argparse
from datetime import datetime
import json
import re
import shutil
import sys
from pathlib import Path

SECTIONS = ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr")
REPORT = re.compile(r"[0-9a-f]{40}-[0-9a-f]{40}\.json")
PR = re.compile(r"[1-9][0-9]*")


def reports(directory):
    return (path for path in directory.iterdir()
            if REPORT.fullmatch(path.name) and path.is_file() and not path.is_symlink())


def read_entry(path):
    report = json.loads(path.read_text("utf-8"))
    meta = report["meta"]
    shas = meta["shas"]
    analyzed_at = datetime.fromisoformat(meta["analyzedAt"])
    pr = int(path.parent.name)
    if (analyzed_at.tzinfo is None or meta["skiaPrNumber"] != pr
            or path.name != f"{shas['prHead']}-{shas['companionHead']}.json"):
        raise ValueError("Report timestamp or identity does not match the archive")
    return analyzed_at, {
        "skiaPr": pr,
        "skiasharpPr": meta.get("skiasharpPrNumber"),
        "upstreamBranch": meta.get("upstreamBranch"),
        "risk": report.get("riskAssessment"),
        "analyzedAt": meta.get("analyzedAt"),
        "skiaHead": shas.get("prHead"),
        "skiasharpHead": shas.get("companionHead"),
        "report": path.name,
        "checks": {key: (report.get(key) or {}).get("status") for key in SECTIONS},
    }


def archived_entry(path):
    try:
        return read_entry(path)
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
        print(f"::warning::Skipping {path}: {error}", file=sys.stderr)
        return None


def pr_directories(root):
    return (path for path in root.iterdir()
            if PR.fullmatch(path.name) and path.is_dir() and not path.is_symlink())


def import_reports(root, incoming):
    paths = [path for directory in pr_directories(incoming) for path in reports(directory)]
    if not paths:
        raise ValueError(f"No paired Skia review reports in {incoming}")
    for path in paths:
        analyzed_at, _ = read_entry(path)
        target = root / path.parent.name / path.name
        previous = archived_entry(target) if target.is_file() else None
        if previous is not None and previous[0] >= analyzed_at:
            print(f"Keeping the existing report for {target}: the replay is not newer")
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, target)


def build_index(root):
    items = []
    for directory in sorted(pr_directories(root), key=lambda d: -int(d.name)):
        candidates = [entry for path in reports(directory) if (entry := archived_entry(path)) is not None]
        if not candidates:
            (directory / "latest.json").unlink(missing_ok=True)
            continue
        _, item = max(candidates, key=lambda candidate: (candidate[0], candidate[1]["report"]))
        (directory / "latest.json").write_text(json.dumps({"report": item["report"]}) + "\n", "utf-8")
        items.append(item)
    index = {"schemaVersion": "1.0", "count": len(items), "items": items}
    (root / "index.json").write_text(json.dumps(index, indent=2, ensure_ascii=False) + "\n", "utf-8")
    return index


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--incoming", type=Path, help="Artifact directory to import before indexing")
    args = parser.parse_args()
    if args.incoming is not None:
        args.directory.mkdir(parents=True, exist_ok=True)
        import_reports(args.directory, args.incoming)
    build_index(args.directory)
