#!/usr/bin/env python3
"""Post or update the advisory Skia review comment on the companion SkiaSharp PR."""
import argparse
from datetime import datetime
import json
import re
import sys
from pathlib import Path

SKILL_SCRIPTS = Path(__file__).resolve().parents[2] / ".agents/skills/review-skia-update/scripts"
sys.path.insert(0, str(SKILL_SCRIPTS))

from automated_review import report_path, validated_report
from common import gh_api as api, is_current

SITE = "https://dotnet.github.io/SkiaSharp/skia-sync/report.html"
MARKER = "<!-- skia-sync-review -->"
META_MARKER = "<!-- skia-sync-review-meta:"


def comment_metadata(body):
    match = re.search(r"^<!-- skia-sync-review-meta: (.+) -->$", body, re.MULTILINE)
    if not match:
        return None
    try:
        return json.loads(match.group(1))
    except json.JSONDecodeError:
        return None


def same_pair(left, right):
    left_meta = comment_metadata(left)
    right_meta = comment_metadata(right)
    if not left_meta or not right_meta:
        return False
    return all(left_meta.get(key) == right_meta.get(key) for key in (
        "skiaPrNumber", "skiasharpPrNumber", "skiaHead", "skiasharpHead",
    ))


def is_not_older(existing, incoming):
    existing_meta = comment_metadata(existing)
    incoming_meta = comment_metadata(incoming)
    if not existing_meta or not incoming_meta:
        return False
    try:
        existing_time = datetime.fromisoformat(existing_meta["analyzedAt"].replace("Z", "+00:00"))
        incoming_time = datetime.fromisoformat(incoming_meta["analyzedAt"].replace("Z", "+00:00"))
    except (KeyError, TypeError, ValueError):
        return False
    try:
        return existing_time >= incoming_time
    except TypeError:
        return False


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
    return report


def comment_body(report):
    meta = report["meta"]
    shas = meta["shas"]
    url = f"{SITE}?pr={meta['skiaPrNumber']}&skia={shas['prHead']}&skiasharp={shas['companionHead']}"
    metadata = {
        "skiaPrNumber": meta["skiaPrNumber"],
        "skiasharpPrNumber": meta["skiasharpPrNumber"],
        "skiaHead": shas["prHead"],
        "skiasharpHead": shas["companionHead"],
        "analyzedAt": meta["analyzedAt"],
    }
    return (
        f"{MARKER}\n"
        f"{META_MARKER} {json.dumps(metadata, separators=(',', ':'))} -->\n"
        f"**Automated Skia sync review is ready.**\n\n"
        f"[Open the full review for this revision pair]({url}). "
        "The report may take a moment to publish. "
        "Advisory only; this does not approve either PR."
    )


def post_comment(source):
    report = read_review(source)
    meta = report["meta"]
    shas = meta["shas"]
    if not is_current(meta["skiaPrNumber"], meta["skiasharpPrNumber"], shas["prHead"], shas["companionHead"]):
        return
    new_body = comment_body(report)
    body = {"body": new_body}
    endpoint = f"repos/dotnet/SkiaSharp/issues/{meta['skiasharpPrNumber']}/comments"
    for page in api(endpoint, "--paginate", "--slurp"):
        for comment in page:
            if comment["user"]["login"] == "github-actions[bot]" and comment["body"].startswith(MARKER):
                if same_pair(comment["body"], new_body) and is_not_older(comment["body"], new_body):
                    return
                if comment["body"] != new_body and is_current(
                    meta["skiaPrNumber"], meta["skiasharpPrNumber"], shas["prHead"], shas["companionHead"]
                ):
                    api(f"repos/dotnet/SkiaSharp/issues/comments/{comment['id']}", "-X", "PATCH", data=body)
                return
    if is_current(meta["skiaPrNumber"], meta["skiasharpPrNumber"], shas["prHead"], shas["companionHead"]):
        api(endpoint, "-X", "POST", data=body)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="The aw-data artifact's skia-sync directory")
    post_comment(parser.parse_args().source)
