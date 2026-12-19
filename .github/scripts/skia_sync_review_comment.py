#!/usr/bin/env python3
"""Post or update the advisory Skia review comment on the companion SkiaSharp PR."""
import argparse
from datetime import datetime
from html import escape
import json
import os
import re
import sys
from pathlib import Path
from textwrap import shorten

SKILL_SCRIPTS = Path(__file__).resolve().parents[2] / ".agents/skills/review-skia-update/scripts"
sys.path.insert(0, str(SKILL_SCRIPTS))

from automated_review import report_path, validated_report
from common import gh_api as api, is_current

SITE = "https://dotnet.github.io/SkiaSharp/skia-sync/report.html"
MARKER = "<!-- skia-sync-review -->"
META_MARKER = "<!-- skia-sync-review-meta:"
CHECKS = {
    "generatedFiles": "Generated files",
    "upstreamIntegrity": "Upstream integrity",
    "interopIntegrity": "Interop integrity",
    "depsAudit": "DEPS",
    "companionPr": "Companion PR",
}
STATUS = {"PASS": "✅ Pass", "REVIEW_REQUIRED": "🔍 Review required", "FAIL": "❌ Fail"}


def plain_text(text, width=1500):
    """Render agent prose as literal text: no Markdown, HTML, mentions, issue links, or autolinks."""
    text = shorten(" ".join(str(text).split()), width=width, placeholder="…")
    text = re.sub(r"@|#(?=\d)|\bhttps?(?=://)|\bwww(?=\.)",
                  lambda match: match[0] + "\u200b", text, flags=re.IGNORECASE)
    # Backslash-escape Markdown syntax; escape() then handles HTML-significant characters.
    text = re.sub(r"([\\`*_{}\[\]()!|~#+\-])", r"\\\1", text)
    text = re.sub(r"^(\d+)([.)])", r"\1\\\2", text)
    return escape(text)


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
    rows = "\n".join(
        f"| {label} | {STATUS.get(report[key]['status'], escape(str(report[key]['status'])))} |"
        for key, label in CHECKS.items()
    )
    return (
        f"{MARKER}\n"
        f"{META_MARKER} {json.dumps(metadata, separators=(',', ':'))} -->\n"
        f"## Skia sync review: {report['riskAssessment']} risk\n\n"
        f"Reviewed dotnet/skia `{shas['prHead'][:10]}` with SkiaSharp `{shas['companionHead'][:10]}`.\n\n"
        f"{plain_text(report['summary'])}\n\n"
        f"| Check | Result |\n|---|---|\n{rows}\n\n"
        f"[Open the full review]({url}) (it may take a minute to publish). "
        "Advisory only; this does not approve either PR."
    )


def post_comment(source, *, preview=False):
    report = read_review(source)
    if preview:
        summary = Path(os.environ.get("GITHUB_STEP_SUMMARY", os.devnull))
        with summary.open("a", encoding="utf-8") as output:
            output.write("### Comment preview (not posted)\n\n" + comment_body(report) + "\n")
        print(comment_body(report))
        return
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
    parser.add_argument("--preview", action="store_true",
                        help="Write the comment to the job summary instead of posting it")
    args = parser.parse_args()
    post_comment(args.source, preview=args.preview)
