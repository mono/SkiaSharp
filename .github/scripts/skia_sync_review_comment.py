#!/usr/bin/env python3
"""Post or update the advisory Skia review comment on the companion SkiaSharp PR."""
import argparse
import re
import sys
from html import escape
from pathlib import Path
from textwrap import shorten

SKILL_SCRIPTS = Path(__file__).resolve().parents[2] / ".agents/skills/review-skia-update/scripts"
sys.path.insert(0, str(SKILL_SCRIPTS))

from automated_review import report_path, validated_report
from common import gh_api as api, is_current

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
    return report


def comment_body(report):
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
        f"[Full review for this revision pair]({url}) (available after data publication). "
        "Advisory only; this does not approve either PR."
    )


def post_comment(source):
    report = read_review(source)
    meta = report["meta"]
    shas = meta["shas"]
    if not is_current(meta["skiaPrNumber"], meta["skiasharpPrNumber"], shas["prHead"], shas["companionHead"]):
        return
    body = {"body": comment_body(report)}
    endpoint = f"repos/dotnet/SkiaSharp/issues/{meta['skiasharpPrNumber']}/comments"
    for page in api(endpoint, "--paginate", "--slurp"):
        for comment in page:
            if comment["user"]["login"] == "github-actions[bot]" and comment["body"].startswith(MARKER):
                if comment["body"] != body["body"]:
                    api(f"repos/dotnet/SkiaSharp/issues/comments/{comment['id']}", "-X", "PATCH", data=body)
                return
    api(endpoint, "-X", "POST", data=body)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="The aw-data artifact's skia-sync directory")
    post_comment(parser.parse_args().source)
