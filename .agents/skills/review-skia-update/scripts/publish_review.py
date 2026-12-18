#!/usr/bin/env python3
"""Publish validated Skia sync data and link the currently reviewed pair."""
import argparse
import json
import shutil
from pathlib import Path

from automated_review import report_path, validated_report
from common import gh_api as api, is_current
from review_index import build_index

SITE = "https://dotnet.github.io/SkiaSharp/skia-sync/report.html"
MARKER = "<!-- skia-sync-review -->"


def review_metadata(source):
    files = list(source.rglob("*"))
    reports = [path for path in files if path.is_file()]
    if len(reports) != 1 or any(path.is_symlink() for path in files):
        raise ValueError("Expected exactly one regular review file")
    path = reports[0]
    report = validated_report(path)
    meta = report["meta"]
    shas = meta["shas"]
    if path.relative_to(source) != report_path(meta["skiaPrNumber"], shas["prHead"], shas["companionHead"]):
        raise ValueError("Artifact filename does not match the reviewed pair")
    return path, meta


def current(meta):
    return is_current(meta["skiaPrNumber"], meta["skiasharpPrNumber"],
                      meta["shas"]["prHead"], meta["shas"]["companionHead"])


def persist(source, dest):
    report, meta = review_metadata(source)
    path = dest / report.relative_to(source)
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists():
        shutil.copyfile(report, path)
    latest = path.parent / "latest.json"
    if not latest.exists() or current(meta):
        latest.write_text(json.dumps({"report": path.name}) + "\n")
    build_index(dest)


def notify(source):
    _, meta = review_metadata(source)
    if not current(meta):
        return
    pr = meta["skiaPrNumber"]
    shas = meta["shas"]
    url = f"{SITE}?pr={pr}&skia={shas['prHead']}&skiasharp={shas['companionHead']}"
    body = {"body": f"{MARKER}\n[Skia sync review for this revision pair]({url}). "
                    "Advisory only; this does not approve either PR."}
    endpoint = f"repos/dotnet/SkiaSharp/issues/{meta['skiasharpPrNumber']}/comments"
    for page in api(endpoint, "--paginate", "--slurp"):
        for comment in page:
            if comment["user"]["login"] == "github-actions[bot]" and comment["body"].startswith(MARKER):
                if comment["body"] != body["body"]:
                    api(f"repos/dotnet/SkiaSharp/issues/comments/{comment['id']}", "-X", "PATCH", data=body)
                return
    api(endpoint, "-X", "POST", data=body)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("dest", type=Path, nargs="?")
    args = parser.parse_args()
    if args.dest is None:
        notify(args.source)
    else:
        persist(args.source, args.dest)


if __name__ == "__main__":
    main()
