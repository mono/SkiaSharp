#!/usr/bin/env python3
"""Validate, store and address merge messages for an exact Skia sync pair."""
import argparse
import base64
import hashlib
import json
import re
from datetime import datetime, timezone
from pathlib import Path

from common import NUMBER, SHA, SYNC_BRANCH, TRUSTED_BASE, gh_api

SKIA = "dotnet/skia"
SHARP = "dotnet/SkiaSharp"
DATA_KEY = "skia-sync-messages"
COMMENT_MARKER = "<!-- skia-sync-review -->"
BOT_ID = 41898282


def require(condition, message):
    if not condition:
        raise ValueError(message)


def number(value):
    require(NUMBER.fullmatch(str(value)), f"Invalid PR number: {value!r}")
    return int(value)


def pair(skia_pr, sharp_pr, skia_head, sharp_head):
    require(all(isinstance(sha, str) and SHA.fullmatch(sha) for sha in (skia_head, sharp_head)),
            "Expected two full commit SHAs")
    return {
        "skia_pr": number(skia_pr), "skiasharp_pr": number(sharp_pr),
        "skia_head": skia_head, "skiasharp_head": sharp_head,
    }


def path_for(revisions):
    return Path(str(revisions["skia_pr"])) / (
        f'{revisions["skia_head"]}-{revisions["skiasharp_head"]}.json')


def pr(repo, pr_number):
    return gh_api(f"repos/{repo}/pulls/{number(pr_number)}")


def companion_link(pull, repo):
    links = set(re.findall(
        rf"(?m)^\s*Requires https://github\.com/{re.escape(repo)}/pull/([1-9][0-9]*)[ \t]*\r?$",
        pull["body"] or "", flags=re.IGNORECASE))
    require(len(links) == 1, f'{pull["html_url"]} must have exactly one sync companion')
    return int(links.pop())


def validate_pair(native, parent):
    for repo, pull in ((SKIA, native), (SHARP, parent)):
        require(all(pull[side]["repo"] and pull[side]["repo"]["full_name"].lower() == repo.lower()
                    for side in ("base", "head")),
                f'{pull["html_url"]} is not a same-repository sync PR')
    branch = parent["head"]["ref"]
    require(SYNC_BRANCH.fullmatch(branch) and native["head"]["ref"] == branch,
            "Sync branches do not match")
    sharp_base = parent["base"]["ref"]
    require(TRUSTED_BASE.fullmatch(sharp_base)
            and native["base"]["ref"] == ("skiasharp" if sharp_base == "main" else sharp_base),
            "Unexpected sync base branches")
    require(companion_link(parent, SKIA) == native["number"]
            and companion_link(native, SHARP) == parent["number"], "Sync links are not reciprocal")


def live_revisions(native, parent):
    return pair(native["number"], parent["number"], native["head"]["sha"], parent["head"]["sha"])


def contents(repo, path, ref):
    item = gh_api(f"repos/{repo}/contents/{path}", "-f", f"ref={ref}", "--method", "GET")
    require(item["type"] == "file" and item["encoding"] == "base64", f"Not a regular file: {path}")
    return base64.b64decode(item["content"])


def merge_text(message):
    require(isinstance(message, dict) and set(message) == {"subject", "body"},
            "Expected a message subject and body")
    subject, body = message["subject"], message["body"]
    require(isinstance(subject, str) and 0 < len(subject) <= 120 and subject == subject.strip()
            and subject.isprintable(), "Invalid merge subject")
    require(isinstance(body, str) and 0 < len(body) <= 2500 and body == body.strip()
            and all(char.isprintable() or char == "\n" for char in body), "Invalid merge body")
    return message


def messages(record, expected):
    require(isinstance(record, dict) and set(record) == {*expected, "skia", "skiasharp"}
            and all(type(record[key]) is type(value) and record[key] == value for key, value in expected.items()),
            "Merge messages do not match the exact sync pair")
    return {key: merge_text(record[key]) for key in ("skia", "skiasharp")}


def stamp(revisions, drafts, published_at):
    record = {**revisions, **drafts, "published_at": published_at}
    digest = hashlib.sha256(json.dumps(record, sort_keys=True).encode()).hexdigest()
    return f"<!-- skia-sync-merge-messages:{digest} -->"


def timestamp(value):
    return datetime.strptime(value, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)


def published(record, expected):
    published_at = record["published_at"]
    timestamp(published_at)
    return messages({key: value for key, value in record.items() if key != "published_at"}, expected), published_at


def record_pair(record):
    return pair(*(record[key] for key in ("skia_pr", "skiasharp_pr", "skia_head", "skiasharp_head")))


def persist(source, dest):
    files = [path for path in source.rglob("*") if path.is_file() or path.is_symlink()]
    require(len(files) == 1 and not files[0].is_symlink(), "Expected one regular merge-message record")
    record = json.loads(files[0].read_text())
    revisions = record_pair(record)
    relative = path_for(revisions)
    require(files[0].relative_to(source) == relative, "Merge-message artifact filename mismatch")
    messages(record, revisions)
    target = dest / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    if target.exists():
        published(json.loads(target.read_text()), revisions)
    else:
        record["published_at"] = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        target.write_text(json.dumps(record, ensure_ascii=False, indent=2) + "\n")
    return revisions


def prepare(directory, revisions):
    native, parent = pr(SKIA, revisions["skia_pr"]), pr(SHARP, revisions["skiasharp_pr"])
    validate_pair(native, parent)
    require(native["state"] == parent["state"] == "open" and live_revisions(native, parent) == revisions,
            "Requested merge-message pair is stale")
    directory.mkdir(parents=True, exist_ok=True)
    context = {"pair": revisions}
    for label, repo, pull, head in (("skia", SKIA, native, revisions["skia_head"]),
                                    ("skiasharp", SHARP, parent, revisions["skiasharp_head"])):
        base = pull["base"]["sha"]
        require(SHA.fullmatch(base), "Invalid sync base SHA")
        context[label] = {key: pull[key] for key in ("title", "body", "html_url")}
        context[label].update({
            "base": base, "head": head,
            "compare": f"https://github.com/{repo}/compare/{base}...{head}",
        })
        comparison = gh_api(f"repos/{repo}/compare/{base}...{head}?per_page=30")
        context[label]["commit_subjects"] = [
            item["commit"]["message"].split("\n", 1)[0] for item in comparison["commits"]
        ]
        files = comparison.get("files", [])
        context[label]["files_changed_in_comparison"] = len(files)
        important = ("RELEASE_NOTES", "DEPS", "include/c/", "src/c/", "binding/", "scripts/VERSIONS",
                     "cgmanifest.json", "externals/skia", "eng/", ".github/workflows/")
        files.sort(key=lambda item: not item["filename"].startswith(important))
        context[label]["files"] = [
            {key: item[key] for key in ("filename", "status", "additions", "deletions")}
            for item in files[:80]
        ]
        context[label]["selected_diffs"] = {
            item["filename"]: item["patch"][:2000]
            for item in files[:16] if item["filename"].startswith(important) and "patch" in item
        }
    for name in ("base", "head"):
        manifest = json.loads(contents(SHARP, "cgmanifest.json", context["skiasharp"][name]))
        context["skiasharp"][f"{name}_upstream"] = [
            entry for entry in manifest["registrations"]
            if entry["component"].get("other", {}).get("name") == "skia"
        ]
    (directory / "context.json").write_text(json.dumps(context, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    for command in ("prepare", "stage"):
        sub = commands.add_parser(command)
        sub.add_argument("source", type=Path)
        if command == "stage":
            sub.add_argument("dest", type=Path)
        for field in ("skia_pr", "skiasharp_pr", "skia_head", "skiasharp_head"):
            sub.add_argument(field)
    args = parser.parse_args()
    revisions = pair(args.skia_pr, args.skiasharp_pr, args.skia_head, args.skiasharp_head)
    if args.command == "prepare":
        prepare(args.source, revisions)
    else:
        require(args.source.is_file() and not args.source.is_symlink(), "Merge-message result is missing")
        require(args.source.stat().st_size <= 16_384, "Merge-message result is too large")
        drafts = json.loads(args.source.read_text())
        require(isinstance(drafts, dict) and set(drafts) == {"skia", "skiasharp"},
                "Expected only the two proposed messages")
        record = {**drafts, **revisions}
        messages(record, revisions)
        path = args.dest / path_for(revisions)
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(record, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    main()
