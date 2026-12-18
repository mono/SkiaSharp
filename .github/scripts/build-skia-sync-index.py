#!/usr/bin/env python3
"""Rebuild skia-sync/index.json and each <skiaPR>/latest.json after persistence.

<skiaPR> is a dotnet/skia PR number. Its newest report by analysis time becomes
latest.json; the review gate already skips pairs that are no longer current.
Unreadable entries are skipped so one bad report never hides the rest.
"""
import argparse
import json
import re
import sys
from pathlib import Path

SECTIONS = ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr")
REPORT = re.compile(r"[0-9a-f]{40}-[0-9a-f]{40}\.json")


def newest(directory):
    reports = []
    for path in directory.iterdir():
        if REPORT.fullmatch(path.name) and path.is_file() and not path.is_symlink():
            report = json.loads(path.read_text("utf-8"))
            reports.append((report["meta"]["analyzedAt"], path.name, report))
    if not reports:
        raise ValueError("No reports")
    return max(reports)[1:]


def entry(directory):
    name, report = newest(directory)
    (directory / "latest.json").write_text(json.dumps({"report": name}) + "\n", "utf-8")
    meta = report.get("meta") or {}
    shas = meta.get("shas") or {}
    return {
        "skiaPr": int(directory.name),
        "skiasharpPr": meta.get("skiasharpPrNumber"),
        "upstreamBranch": meta.get("upstreamBranch"),
        "risk": report.get("riskAssessment"),
        "analyzedAt": meta.get("analyzedAt"),
        "skiaHead": shas.get("prHead"),
        "skiasharpHead": shas.get("companionHead"),
        "report": name,
        "checks": {key: (report.get(key) or {}).get("status") for key in SECTIONS},
    }


def build_index(root):
    root = Path(root)
    items = []
    for directory in sorted((d for d in root.iterdir() if d.name.isdigit()), key=lambda d: -int(d.name)):
        try:
            items.append(entry(directory))
        except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
            print(f"::warning::Skipping {directory.name}: {error}", file=sys.stderr)
    index = {"schemaVersion": "1.0", "count": len(items), "items": items}
    (root / "index.json").write_text(json.dumps(index, indent=2, ensure_ascii=False) + "\n", "utf-8")
    return index


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    build_index(parser.parse_args().directory)
