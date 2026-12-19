#!/usr/bin/env python3
"""Import Skia reports and rebuild skia-sync/index.json and <skiaPR>/latest.json.

<skiaPR> is a dotnet/skia PR number. Only a report for both open PRs' current
heads can advance latest.json. The index lists the reports selected by those
pointers. An older replay never replaces a newer report for the same pair.
"""
import argparse
from datetime import datetime
import json
import re
import shutil
import subprocess
import sys
from pathlib import Path

SECTIONS = ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr")
REPORT = re.compile(r"[0-9a-f]{40}-[0-9a-f]{40}\.json")
PR = re.compile(r"[1-9][0-9]*")


def read_entry(path):
    report = json.loads(path.read_text("utf-8"))
    meta = report["meta"]
    shas = meta["shas"]
    analyzed_at = datetime.fromisoformat(meta["analyzedAt"])
    pr = int(path.parent.name)
    companion = meta["skiasharpPrNumber"]
    if (analyzed_at.tzinfo is None or meta["skiaPrNumber"] != pr
            or type(companion) is not int or companion < 1
            or path.name != f"{shas['prHead']}-{shas['companionHead']}.json"):
        raise ValueError("Report timestamp or identity does not match the archive")
    return analyzed_at, {
        "skiaPr": pr,
        "skiasharpPr": companion,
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


def is_current(item):
    pairs = (("skia", item["skiaPr"], item["skiaHead"]),
             ("SkiaSharp", item["skiasharpPr"], item["skiasharpHead"]))
    for repo, pr, head in pairs:
        live = json.loads(subprocess.check_output(["gh", "api", f"repos/dotnet/{repo}/pulls/{pr}"]))
        if live["state"] != "open" or live["head"]["sha"] != head:
            return False
    return True


def import_report(root, incoming):
    entries = list(incoming.rglob("*"))
    files = [path for path in entries if path.is_file()]
    if len(files) != 1 or any(path.is_symlink() for path in entries):
        raise ValueError(f"Expected exactly one regular Skia review in {incoming}")
    path = files[0]
    relative = path.relative_to(incoming)
    if len(relative.parts) != 2 or not PR.fullmatch(path.parent.name) or not REPORT.fullmatch(path.name):
        raise ValueError(f"Invalid Skia review path: {relative}")
    analyzed_at, item = read_entry(path)
    current = is_current(item)
    target = root / relative
    previous = archived_entry(target) if target.is_file() else None
    if previous is not None and previous[0] >= analyzed_at:
        print(f"Keeping the existing report for {target}: the replay is not newer")
    else:
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, target)
    if current:
        (target.parent / "latest.json").write_text(json.dumps({"report": target.name}) + "\n", "utf-8")
    else:
        print(f"Not promoting {relative}: the reviewed pair is no longer current")


def build_index(root):
    items = []
    for directory in sorted(pr_directories(root), key=lambda d: -int(d.name)):
        pointer = directory / "latest.json"
        if not pointer.exists():
            continue
        try:
            name = json.loads(pointer.read_text("utf-8"))["report"]
            if not REPORT.fullmatch(name):
                raise ValueError("Invalid review pointer")
        except (OSError, ValueError, KeyError, TypeError) as error:
            print(f"::warning::Skipping {pointer}: {error}", file=sys.stderr)
            continue
        if entry := archived_entry(directory / name):
            items.append(entry[1])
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
        import_report(args.directory, args.incoming)
    build_index(args.directory)
