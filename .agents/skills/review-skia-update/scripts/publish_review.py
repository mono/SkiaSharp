#!/usr/bin/env python3
"""Publish validated Skia sync data and link the currently reviewed pair."""
import argparse
import json
import shutil
from pathlib import Path

from automated_review import report_path, validated_report
from common import gh_api as api, is_current
from review_index import build_index
from sync_messages import (BOT_ID, COMMENT_MARKER as MARKER, DATA_KEY, pair, path_for,
                           persist as persist_messages, published, record_pair, stamp)

SITE = "https://dotnet.github.io/SkiaSharp/skia-sync/report.html"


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


def notify(revisions, root):
    skia_pr, sharp_pr = revisions["skia_pr"], revisions["skiasharp_pr"]
    skia_head, sharp_head = revisions["skia_head"], revisions["skiasharp_head"]

    def still_current():
        return is_current(skia_pr, sharp_pr, skia_head, sharp_head)

    if not still_current():
        return
    url = f"{SITE}?pr={skia_pr}&skia={skia_head}&skiasharp={sharp_head}"
    lines = [MARKER, "### Skia sync", "",
             f"[dotnet/skia#{skia_pr}](https://github.com/dotnet/skia/pull/{skia_pr}) at `{skia_head}` · "
             f"[SkiaSharp #{sharp_pr}](https://github.com/dotnet/SkiaSharp/pull/{sharp_pr}) at `{sharp_head}`", ""]
    if (root / "skia-sync" / report_path(skia_pr, skia_head, sharp_head)).is_file():
        lines.append(f"[Review summary for this revision pair]({url}) (advisory only).")
    else:
        lines.append("Review summary for this revision pair has not been published.")
    path = root / DATA_KEY / path_for(revisions)
    if path.is_file():
        drafts, published_at = published(json.loads(path.read_text()), revisions)
        lines.extend(["", stamp(revisions, drafts, published_at), "",
                      "To approve landing with these messages, post `/skia-sync-merge` "
                      "or dispatch **Merge - Skia Sync**."])
        for key, title in (("skia", "dotnet/skia merge commit"), ("skiasharp", "dotnet/SkiaSharp squash commit")):
            message = drafts[key]
            lines.extend(["", f"#### {title}", "", f"    {message['subject']}", "",
                          *(f"    {line}" for line in message["body"].splitlines())])
    else:
        lines.extend(["", "Merge messages for this revision pair have not been published; landing is blocked."])
    body = {"body": "\n".join(lines)}
    endpoint = f"repos/dotnet/SkiaSharp/issues/{sharp_pr}/comments"
    for page in api(endpoint, "--paginate", "--slurp"):
        for comment in page:
            if comment["user"]["id"] == BOT_ID and comment["body"].startswith(MARKER):
                if comment["body"] != body["body"] and still_current():
                    api(f"repos/dotnet/SkiaSharp/issues/comments/{comment['id']}", "-X", "PATCH", data=body)
                return
    if still_current():
        api(endpoint, "-X", "POST", data=body)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=["persist", "notify"])
    parser.add_argument("key", choices=["skia-sync", DATA_KEY])
    parser.add_argument("source", type=Path)
    parser.add_argument("root", type=Path)
    args = parser.parse_args()
    if args.command == "persist":
        (persist if args.key == "skia-sync" else persist_messages)(args.source, args.root / args.key)
        return
    if args.key == "skia-sync":
        _, meta = review_metadata(args.source)
        revisions = pair(meta["skiaPrNumber"], meta["skiasharpPrNumber"],
                         meta["shas"]["prHead"], meta["shas"]["companionHead"])
    else:
        path, = args.source.rglob("*.json")
        revisions = record_pair(json.loads(path.read_text()))
    notify(revisions, args.root)


if __name__ == "__main__":
    main()
