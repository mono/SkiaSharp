#!/usr/bin/env python3
"""Inventory every hard-coded .NET version reference in the repository.

Used by the update-dotnet skill (and documentation/dev/updating-dotnet-version.md)
instead of hand-maintained file lists, which go stale every release.

It scans tracked files for references to the given .NET majors and groups the
hits by area, so a .NET bump can be planned and then verified:

    # Before the bump: what mentions the current and previous majors?
    python3 .agents/skills/update-dotnet/scripts/find-dotnet-references.py 11 10

    # After the bump: anything still treating the old current major as current?
    python3 .agents/skills/update-dotnet/scripts/find-dotnet-references.py 11 --json

Patterns per major N:
  tfm      netN.0 (also netN.0-android..., netN.0-cross images)
  sdk      N.0.<3 digits>  (SDK bands, workload sets, manifest versions)
  docker   sdk|aspnet|runtime|runtime-deps:N.0 image tags
  channel  N.0.x / N.x setup-dotnet style channels
  package  Version="N.0.<n>" package pins (ASP.NET Core, MAUI, extensions)

A second section lists toolchain files that never mention a .NET version but
still had to change in past bumps (Xcode pools, Android API legs, Tizen,
Apple scene manifests, ...). Review them on every bump.

Every hit still needs a human or agent decision: some references are the
intentional TFMPrevious, Tizen, Emscripten mapping or historical text. Paths
that are always historical or generated are excluded.
"""

import argparse
import json
import os
import re
import subprocess
import sys
from collections import defaultdict

EXCLUDED_PREFIXES = (
    "documentation/docfx/releases/",
    "documentation/docfx/api/",
    "externals/",
    "output/",
    ".agents/skills/release-notes/samples/",
)
EXCLUDED_SUFFIXES = (
    ".generated.cs",
    ".lock.yml",
    ".png", ".jpg", ".jpeg", ".gif", ".ico", ".svg", ".webp",
    ".dll", ".so", ".dylib", ".a", ".lib", ".zip", ".nupkg", ".snk",
    ".ttf", ".otf", ".woff", ".woff2",
)
MAX_FILE_BYTES = 2 * 1024 * 1024

# Files with no .NET version string that a new SDK/workload still forces you to revisit.
TOOLCHAIN_REVIEW = [
    ("scripts/azure-templates-variables.yml", "XCODE_VERSION(_NATIVE), EMSCRIPTEN_VERSION, ANDROID_PLATFORM_VERSIONS, Tizen manifest band"),
    ("scripts/azure-pipelines-complete.yml", "public macOS pool/image must carry the workload's recommended Xcode"),
    ("scripts/azure-pipelines-package.yml", "internal package macOS pool/image"),
    ("scripts/azure-pipelines-tests.yml", "internal tests macOS pool/image"),
    ("scripts/azure-templates-stages-tests.yml", "oldest/latest Android API and iOS simulator legs"),
    ("scripts/azure-templates-jobs-bootstrapper.yml", "Android build-tools versions, agent cleanup wiring"),
    ("scripts/azure-templates-jobs-samples.yml", "tvOS simulator install on the macOS sample image"),
    ("scripts/azure-templates-stages-native-macos.yml", "tvOS simulator install for native macOS builds"),
    ("scripts/azure-templates-stages-native-wasm.yml", "Emscripten build matrix (add the new SDK's emsdk)"),
    ("scripts/azure-templates-stages-native-merge.yml", "native_wasm_<emsdk>_* artifact lists"),
    ("scripts/infra/managed/install-openjdk.ps1", "JDK architecture on new agent images"),
    ("scripts/infra/native/shared/free-disk-space.ps1", "agent disk headroom (bigger SDKs/images)"),
    ("binding/SkiaSharp.NativeAssets.Tizen/SkiaSharp.NativeAssets.Tizen.csproj", "Tizen TFM: stays on the last band Samsung ships"),
    ("binding/HarfBuzzSharp.NativeAssets.Tizen/HarfBuzzSharp.NativeAssets.Tizen.csproj", "Tizen TFM"),
    ("binding/SkiaSharp.NativeAssets.WebAssembly/buildTransitive/SkiaSharp.targets", "TFM -> Emscripten NativeFileReference mapping"),
    ("binding/HarfBuzzSharp.NativeAssets.WebAssembly/buildTransitive/HarfBuzzSharp.targets", "TFM -> Emscripten mapping"),
    ("binding/IncludeNativeAssets.SkiaSharp.targets", "TFM -> Emscripten mapping (source builds)"),
    ("binding/IncludeNativeAssets.HarfBuzzSharp.targets", "TFM -> Emscripten mapping (source builds)"),
    ("source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SkiaSharp.Views.Blazor.csproj", "TFM order for static web asset packing; ASP.NET Core pin"),
    ("source/SkiaSharp.Views.Uno/SkiaSharp.Views.Uno.WinUI/SkiaSharp.Views.Uno.WinUI.csproj", "Uno.WinUI pin must be built against the new GA workloads"),
    ("scripts/VERSIONS.txt", "Uno, MAUI and API-diff reference pack pins"),
    ("scripts/infra/docs/api-diff-tools.cake", "API-diff reference packs follow TFMCurrent"),
    ("tests/SkiaSharp.Tests.Devices/SkiaSharp.Tests.Devices.csproj", "device test linker/self-contained settings and OS minimums"),
    ("samples/Basic/Android/SkiaSharpSample/SkiaSharpSample.csproj", "Android RIDs (runtime pack architectures)"),
    ("samples/Basic/Android/SkiaSharpSample/Properties/AndroidManifest.xml", "hard-coded uses-sdk vs new minimum API"),
    ("samples/Basic/UnoPlatform/SkiaSharpSample/Platforms/iOS/Info.plist", "Xcode SDK requirements (scene manifest)"),
    ("samples/Gallery/Uno/Platforms/iOS/Info.plist", "Xcode SDK requirements (scene manifest)"),
    ("tests/SkiaSharp.Tests.Samples/Utils/BrowserRunningApp.cs", "browser environment pins for new WASM runtime"),
    ("tests/Goldens/Samples/", "macOS golden images re-baseline when the agent macOS changes"),
]

# Ordered: first matching prefix wins.
AREAS = [
    ("window", ("global.json", "source/SkiaSharp.Build.props", "scripts/azure-templates-variables.yml")),
    ("docker", ("Dockerfile",)),
    ("binding", ("binding/",)),
    ("source", ("source/",)),
    ("native", ("native/",)),
    ("ci-pipelines", ("scripts/azure-",)),
    ("cake-and-scripts", ("build.cake", "scripts/", "eng/")),
    ("tests", ("tests/",)),
    ("samples", ("samples/",)),
    ("benchmarks", ("benchmarks/",)),
    ("utils", ("utils/",)),
    ("github-workflows", (".github/workflows/",)),
    ("skills", (".agents/", ".github/skills/", ".github/instructions/", ".github/copilot")),
    ("docs", ("documentation/", "AGENTS.md", "CONTRIBUTING.md", "README.md")),
]


def area_for(path):
    name = os.path.basename(path)
    for area, prefixes in AREAS:
        for prefix in prefixes:
            if prefix == "Dockerfile":
                if name.startswith("Dockerfile") or name.endswith(".Dockerfile"):
                    return area
            elif path == prefix or path.startswith(prefix):
                return area
    return "other"


def patterns_for(major):
    m = re.escape(str(major))
    return {
        "tfm": re.compile(rf"(?<![\w.])net{m}\.0(?!\d)"),
        "sdk": re.compile(rf"(?<![\w.]){m}\.0\.\d{{3}}(?!\d)"),
        "docker": re.compile(rf"\b(?:sdk|aspnet|runtime|runtime-deps):{m}\.0(?!\d)"),
        "channel": re.compile(rf"(?<![\w.]){m}\.(?:0\.)?x\b"),
        "package": re.compile(rf"Version=\"{m}\.0\.\d{{1,3}}(?:-[^\"]*)?\""),
    }


def tracked_files(root):
    out = subprocess.run(["git", "ls-files", "-z"], cwd=root, check=True,
                         capture_output=True).stdout.decode("utf-8", "replace")
    for path in out.split("\0"):
        if not path or path.startswith(EXCLUDED_PREFIXES) or path.endswith(EXCLUDED_SUFFIXES):
            continue
        if "/bin/" in path or "/obj/" in path:
            continue
        yield path


def scan(root, majors):
    compiled = {major: patterns_for(major) for major in majors}
    hits = []
    for path in tracked_files(root):
        full = os.path.join(root, path)
        try:
            if os.path.getsize(full) > MAX_FILE_BYTES:
                continue
            with open(full, "r", encoding="utf-8") as f:
                lines = f.readlines()
        except (OSError, UnicodeDecodeError):
            continue
        for number, line in enumerate(lines, 1):
            for major, pats in compiled.items():
                kinds = [kind for kind, pat in pats.items() if pat.search(line)]
                if kinds:
                    hits.append({
                        "major": major,
                        "kinds": kinds,
                        "area": area_for(path),
                        "path": path,
                        "line": number,
                        "text": line.strip()[:200],
                    })
    return hits


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("majors", nargs="+", type=int, help=".NET major versions to look for, e.g. 11 10")
    parser.add_argument("--json", action="store_true", help="emit JSON instead of a grouped report")
    parser.add_argument("--area", action="append", help="only report these areas (repeatable)")
    args = parser.parse_args()

    root = subprocess.run(["git", "rev-parse", "--show-toplevel"], check=True,
                          capture_output=True, text=True).stdout.strip()
    hits = scan(root, args.majors)
    if args.area:
        hits = [h for h in hits if h["area"] in args.area]

    if args.json:
        json.dump(hits, sys.stdout, indent=2)
        print()
        return

    by_area = defaultdict(list)
    for hit in hits:
        by_area[hit["area"]].append(hit)
    order = [a for a, _ in AREAS] + ["other"]
    print(f"# .NET version references for majors {', '.join(map(str, args.majors))}\n")
    for area in order:
        items = by_area.get(area)
        if not items:
            continue
        files = sorted({h["path"] for h in items})
        print(f"## {area} ({len(items)} hits in {len(files)} files)\n")
        for hit in items:
            print(f"- {hit['path']}:{hit['line']} [net{hit['major']} {'/'.join(hit['kinds'])}] {hit['text']}")
        print()
    print(f"Total: {len(hits)} hits in {len({h['path'] for h in hits})} files\n")
    print("## toolchain files to review (no version string)\n")
    for path, why in TOOLCHAIN_REVIEW:
        exists = os.path.exists(os.path.join(root, path))
        print(f"- {path}{'' if exists else ' (MISSING - update this list)'}: {why}")


if __name__ == "__main__":
    main()
