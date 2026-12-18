#!/usr/bin/env python3
"""Rebuild ai-triage/index.json from every ai-triage/<number>/triage.json.

Usage: build-ai-triage-index.py <ai-triage-dir> [--incoming path] [--repo owner/name] [--no-fetch]

Issue titles are not stored in triage.json, so they are reused from the
previous index and only missing titles are fetched (GraphQL, batched) when
GH_TOKEN or GITHUB_TOKEN is set. Titles that cannot be resolved are null.
"""

import argparse
import json
import os
import shutil
import sys
import urllib.request
from pathlib import Path

BATCH = 100


def value(node):
    if isinstance(node, dict):
        return node.get("value")
    return node if isinstance(node, str) else None


def entry(data):
    meta = data.get("meta", {})
    classification = data.get("classification", {})
    signals = data.get("evidence", {}).get("bugSignals", {})
    return {
        "number": meta.get("number"),
        "title": None,
        "type": value(classification.get("type")),
        "area": value(classification.get("area")),
        "severity": signals.get("severity"),
        "platforms": [value(p) for p in classification.get("platforms", []) if value(p)],
        "analyzedAt": meta.get("analyzedAt"),
        "schemaVersion": meta.get("schemaVersion"),
    }


def fetch_titles(repo, numbers, token):
    owner, name = repo.split("/", 1)
    titles = {}
    for start in range(0, len(numbers), BATCH):
        chunk = numbers[start:start + BATCH]
        fields = " ".join(
            f"i{n}: issueOrPullRequest(number: {n}) {{ ... on Issue {{ title }} ... on PullRequest {{ title }} }}"
            for n in chunk
        )
        query = f'query {{ repository(owner: "{owner}", name: "{name}") {{ {fields} }} }}'
        request = urllib.request.Request(
            "https://api.github.com/graphql",
            data=json.dumps({"query": query}).encode(),
            headers={"Authorization": f"bearer {token}", "Content-Type": "application/json"},
        )
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                result = json.load(response)
        except Exception as error:  # titles are best-effort; never block persistence
            print(f"::warning::Could not fetch issue titles: {error}", file=sys.stderr)
            return titles
        repository = (result.get("data") or {}).get("repository") or {}
        for key, node in repository.items():
            if node and node.get("title"):
                titles[int(key[1:])] = node["title"]
    return titles


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("--incoming", type=Path, help="Artifact directory to copy before indexing")
    parser.add_argument("--repo", default=os.environ.get("GITHUB_REPOSITORY", "dotnet/SkiaSharp"))
    parser.add_argument("--no-fetch", action="store_true")
    args = parser.parse_args()

    if args.incoming is not None:
        shutil.copytree(args.incoming, args.directory, dirs_exist_ok=True)

    index_path = args.directory / "index.json"
    known = {}
    if index_path.exists():
        try:
            known = {i["number"]: i.get("title") for i in json.loads(index_path.read_text("utf-8"))["issues"]}
        except (ValueError, KeyError, TypeError):
            known = {}

    issues = []
    for path in sorted(args.directory.glob("*/triage.json"), key=lambda p: int(p.parent.name) if p.parent.name.isdigit() else -1):
        if not path.parent.name.isdigit():
            continue
        try:
            item = entry(json.loads(path.read_text("utf-8")))
        except ValueError as error:
            print(f"::warning::Skipping {path}: {error}", file=sys.stderr)
            continue
        item["number"] = int(path.parent.name)
        item["title"] = known.get(item["number"])
        issues.append(item)

    token = os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN")
    missing = [i["number"] for i in issues if not i["title"]]
    if missing and token and not args.no_fetch:
        titles = fetch_titles(args.repo, missing, token)
        for item in issues:
            item["title"] = item["title"] or titles.get(item["number"])

    index = {"schemaVersion": "1.0", "count": len(issues), "issues": issues}
    index_path.write_text(json.dumps(index, indent=2, ensure_ascii=False) + "\n", "utf-8")
    print(f"Wrote {index_path} with {len(issues)} issues ({sum(1 for i in issues if not i['title'])} without titles)")


if __name__ == "__main__":
    main()
