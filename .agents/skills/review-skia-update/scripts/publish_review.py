#!/usr/bin/env python3
"""Publish validated Skia sync data and summarize the currently reviewed pair."""
import argparse
import json
import re
import shutil
from html import escape
from pathlib import Path
from textwrap import shorten

from automated_review import report_path, validated_report
from common import gh_api as api, is_current
from review_index import build_index

SITE = "https://dotnet.github.io/SkiaSharp/skia-sync/report.html"
MARKER = "<!-- skia-sync-review -->"


def read_review(source):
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
    return path, report


def revision_pair(meta):
    shas = meta["shas"]
    return meta["skiaPrNumber"], meta["skiasharpPrNumber"], shas["prHead"], shas["companionHead"]


def persist(source, dest):
    source_path, report = read_review(source)
    path = dest / source_path.relative_to(source)
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists():
        shutil.copyfile(source_path, path)
    latest = path.parent / "latest.json"
    if not latest.exists() or is_current(*revision_pair(report["meta"])):
        latest.write_text(json.dumps({"report": path.name}) + "\n")
    build_index(dest)


def review_comment(report):
    meta = report["meta"]
    shas = meta["shas"]
    url = f"{SITE}?pr={meta['skiaPrNumber']}&skia={shas['prHead']}&skiasharp={shas['companionHead']}"
    summary = shorten(report["summary"], width=800, placeholder="...")
    # Keep agent-authored prose from generating mentions or links in the bot's comment.
    summary = re.sub(r"@|#(?=\d)|\bhttps?(?=://)|\bwww(?=\.)",
                     lambda match: match[0] + "\u200b", summary, flags=re.IGNORECASE)
    return (
        f"{MARKER}\n"
        f"**Skia sync review: {report['riskAssessment']} risk**\n\n"
        f"<blockquote>{escape(summary)}</blockquote>\n\n"
        f"[Full review for this revision pair]({url}). "
        "Advisory only; this does not approve either PR."
    )


def notify(source, dest):
    source_path, incoming = read_review(source)
    pair = revision_pair(incoming["meta"])
    if not is_current(*pair):
        return
    # A replay can carry different annotations for an already-published pair.
    report = validated_report(dest / source_path.relative_to(source))
    if revision_pair(report["meta"]) != pair:
        raise ValueError("Published report does not match the reviewed pair")
    body = {"body": review_comment(report)}
    endpoint = f"repos/dotnet/SkiaSharp/issues/{report['meta']['skiasharpPrNumber']}/comments"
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
    parser.add_argument("dest", type=Path)
    parser.add_argument("--notify", action="store_true", help="Update the advisory comment for a published review")
    args = parser.parse_args()
    if args.notify:
        notify(args.source, args.dest)
    else:
        persist(args.source, args.dest)


if __name__ == "__main__":
    main()
