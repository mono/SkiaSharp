#!/usr/bin/env python3
"""Rebuild skia-sync/index.json from each dotnet/skia PR's latest review.

Each item summarises <skiaPR>/latest.json's report; <skiaPR> is a dotnet/skia
PR number. Unreadable entries are skipped so one bad report never hides the rest.
"""
import argparse
import json
import sys
from pathlib import Path

SECTIONS = ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr")


def entry(directory):
    name = json.loads((directory / "latest.json").read_text("utf-8"))["report"]
    if Path(name).name != name:
        raise ValueError(f"Invalid report name {name!r}")
    report = json.loads((directory / name).read_text("utf-8"))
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
    reviews = []
    for directory in sorted((d for d in root.iterdir() if d.name.isdigit()), key=lambda d: -int(d.name)):
        try:
            reviews.append(entry(directory))
        except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
            print(f"::warning::Skipping {directory.name}: {error}", file=sys.stderr)
    index = {"schemaVersion": "1.0", "count": len(reviews), "reviews": reviews}
    (root / "index.json").write_text(json.dumps(index, indent=2, ensure_ascii=False) + "\n", "utf-8")
    return index


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    build_index(parser.parse_args().directory)
