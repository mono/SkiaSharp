#!/usr/bin/env python3
"""Select the target's toolchain and reject committed sync toolchain changes."""

import argparse
import json
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET


PROPS = "source/SkiaSharp.Build.props"
VARIABLES = "scripts/azure-templates-variables.yml"
TOOLCHAIN_PROPERTY = re.compile(r"tfm|tpv|targetframework|targetplatform|sdk|workload|dotnet", re.I)
TOOLCHAIN_VARIABLE = re.compile(
    r"(?m)^  (DOTNET_(?:VERSION|WORKLOAD_\w+|TIZEN_MANIFEST_\w+)):\s*([^\r\n#]+)"
)


def current_tfm(props: str) -> str:
    root = ET.fromstring(props)
    values = [
        (node.text or "").strip()
        for group in root.findall("PropertyGroup") if not group.get("Condition")
        for node in group.findall("TFMCurrent") if not node.get("Condition")
    ]
    if len(values) != 1 or not re.fullmatch(r"net\d+\.\d+", values[0]):
        raise ValueError("Expected exactly one unconditional netN.N TFMCurrent")
    return values[0]


def git(repo: Path, *args: str) -> str:
    return subprocess.check_output(["git", "-C", str(repo), *args], text=True)


def toolchain_variables(text: str) -> list[tuple[str, str]]:
    return sorted((name, value.strip().strip("'\"")) for name, value in TOOLCHAIN_VARIABLE.findall(text))


def select(repo: Path, base: str, output: Path) -> dict[str, str]:
    global_json = git(repo, "show", f"{base}:global.json")
    sdk = json.loads(global_json)["sdk"]["version"]
    variables = toolchain_variables(git(repo, "show", f"{base}:{VARIABLES}"))
    workloads = [value for name, value in variables if name == "DOTNET_WORKLOAD_VERSION"]
    tfm = current_tfm(git(repo, "show", f"{base}:{PROPS}"))
    if not re.fullmatch(r"\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?", sdk):
        raise ValueError("Invalid target SDK version")
    if len(workloads) != 1 or not re.fullmatch(r"\d+\.\d+\.\d+(?:\.\d+)?", workloads[0]):
        raise ValueError("Expected exactly one target DOTNET_WORKLOAD_VERSION")
    output.mkdir(parents=True, exist_ok=True)
    (output / "global.json").write_text(global_json, encoding="utf-8")
    return {"sdk": sdk, "workload": workloads[0], "tfm": tfm}


def xml_toolchain(text: str) -> list:
    if not text:
        return []
    result = []

    def content(node):
        return (
            node.tag, tuple(sorted(node.attrib.items())), (node.text or "").strip(),
            tuple(content(child) for child in node),
        )

    def visit(node, context):
        name = node.tag.rsplit("}", 1)[-1]
        attributes = tuple(sorted(node.attrib.items()))
        if name == "Import" or TOOLCHAIN_PROPERTY.search(name):
            result.append((context, name, content(node)))
        elif any(TOOLCHAIN_PROPERTY.search(key) for key in node.attrib):
            result.append((context, name, attributes))
        for child in node:
            visit(child, (*context, (name, attributes)))

    visit(ET.fromstring(text), ())
    return result


def guard(repo: Path, base: str, head: str = "HEAD") -> None:
    changes = git(repo, "diff", "--name-status", "--no-renames", "-z", base, head, "--").split("\0")
    rejected = []
    for status, path in zip(changes[::2], changes[1::2]):
        if not (Path(path).name == "global.json" or path == VARIABLES
                or Path(path).suffix.lower() in (".props", ".targets", ".csproj", ".fsproj", ".vbproj")):
            continue
        before = "" if status == "A" else git(repo, "show", f"{base}:{path}")
        after = "" if status == "D" else git(repo, "show", f"{head}:{path}")
        if Path(path).name == "global.json":
            changed = before != after
        elif path == VARIABLES:
            changed = toolchain_variables(before) != toolchain_variables(after)
        else:
            changed = xml_toolchain(before) != xml_toolchain(after)
        if changed:
            rejected.append(path)
    if rejected:
        raise ValueError(
            "Committed sync changes alter the target toolchain; explicit review is required. "
            "Report environment mismatches as provisioning failures, not product fixes:\n"
            + "\n".join(rejected)
        )


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("select", "guard", "tfm"))
    parser.add_argument("--repo-root", type=Path, default=Path("."))
    parser.add_argument("--base")
    parser.add_argument("--output-dir", type=Path)
    parser.add_argument("--env-file", type=Path)
    args = parser.parse_args()
    if args.mode == "tfm":
        print(current_tfm((args.repo_root / PROPS).read_text(encoding="utf-8")))
    elif not args.base:
        parser.error("--base is required")
    elif args.mode == "guard":
        guard(args.repo_root, args.base)
    else:
        if not args.output_dir or not args.env_file:
            parser.error("select requires --output-dir and --env-file")
        selected = select(args.repo_root, args.base, args.output_dir)
        print(f"Target {args.base}: SDK {selected['sdk']}, workload set {selected['workload']}, TFM {selected['tfm']}")
        with args.env_file.open("a", encoding="utf-8") as environment:
            for name, value in selected.items():
                environment.write(f"SKIA_SYNC_{name.upper()}={value}\n")


if __name__ == "__main__":
    main()
