"""Verify proposed generated trees with a trusted generator and no PR code execution."""
import os
import re
import subprocess
import tarfile
import tempfile
from pathlib import Path

from check_deps import parse_deps
from check_generated_files import PROJECTS, run_check


def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args])


def unpack(root, sha, dest, *paths):
    """Materialize declared input trees, refusing links and special files."""
    dest.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryFile() as archive:
        subprocess.run(["git", "-C", str(root), "archive", sha, "--", *paths],
                       stdout=archive, check=True)
        archive.seek(0)
        with tarfile.open(fileobj=archive) as entries:
            for entry in entries:
                if not (entry.isfile() or entry.isdir()):
                    raise ValueError(f"Unsupported archived entry: {entry.name}")
                entries.extract(entry, path=dest, filter="data")


def check_pinned_bindings(repo, skia, companion_base, companion_head, skia_head, output, *, local):
    configs = [f"binding/{config}" for config, *_ in PROJECTS]
    tooling = ["utils/SkiaSharpGenerator", "global.json", "nuget.config", *configs]
    if git(repo, "diff", "--name-only", companion_base, companion_head, "--", *tooling):
        raise ValueError("Generator or configuration differs from the trusted companion base")

    deps = parse_deps(git(skia, "show", f"{skia_head}:DEPS").decode())
    harfbuzz = deps["harfbuzz"]
    url, revision = harfbuzz["url"], harfbuzz["revision"]
    if url.rstrip("/") not in {
        "https://github.com/harfbuzz/harfbuzz", "https://github.com/harfbuzz/harfbuzz.git",
        "https://chromium.googlesource.com/external/github.com/harfbuzz/harfbuzz",
        "https://chromium.googlesource.com/external/github.com/harfbuzz/harfbuzz.git",
        "https://skia.googlesource.com/third_party/harfbuzz",
    } or not re.fullmatch(r"[a-f0-9]{40}", revision):
        raise ValueError("Unrecognized HarfBuzz input in Skia DEPS")

    with tempfile.TemporaryDirectory() as work:
        work = Path(work)
        inputs, binary, trusted = (work / name for name in ("inputs", "generator", "trusted"))
        expected = [f"binding/{project}/Generated" for _, _, project, _ in PROJECTS]
        unpack(repo, companion_head, inputs, *expected)
        native = inputs / "externals/skia"
        unpack(skia, skia_head, native, "include", "src")
        hb = work / "harfbuzz"
        hb.mkdir()
        git(hb, "init", "--quiet")
        git(hb, "fetch", "--depth=1", "--no-tags", url, revision)
        if git(hb, "rev-parse", "FETCH_HEAD").decode().strip() != revision:
            raise ValueError("HarfBuzz checkout does not match the recorded revision")
        unpack(hb, revision, native / "third_party/externals/harfbuzz", "src")
        unpack(repo, companion_base, trusted, *tooling)
        subprocess.run(
            ["dotnet", "build", "utils/SkiaSharpGenerator/SkiaSharpGenerator.csproj",
             "--output", str(binary)], cwd=trusted, check=True,
        )
        if not local:
            sdk = Path(os.environ["DOTNET_ROOT"]).resolve()
            image = "skiasharp-review-generator"
            subprocess.run(
                ["docker", "build", "--tag", image, "-"],
                input=("FROM ubuntu:24.04\n"
                       "RUN apt-get update && apt-get install -y --no-install-recommends "
                       "clang libc6-dev libicu74 libssl3t64 zlib1g\n"),
                text=True, check=True,
            )

        def generate(config, root, dest, log):
            if local:
                subprocess.run(
                    ["dotnet", str(binary / "SkiaSharpGenerator.dll"), "generate",
                     "--root", str(root), "--config", str(trusted / "binding" / config),
                     "--output", str(dest)],
                    cwd=work, stdout=log, stderr=subprocess.STDOUT, check=True,
                )
                return
            subprocess.run(
                ["docker", "run", "--rm", "--network=none", "--read-only", "--cap-drop=ALL",
                 "--security-opt=no-new-privileges", "--user", f"{os.getuid()}:{os.getgid()}",
                 "--tmpfs", "/tmp:rw,noexec,nosuid", "--env", "DOTNET_CLI_HOME=/tmp",
                 "--volume", f"{sdk}:/sdk:ro", "--volume", f"{binary}:/generator:ro",
                 "--volume", f"{trusted / 'binding'}:/config:ro", "--volume", f"{inputs}:/inputs:ro",
                 "--volume", f"{dest.parent}:/results",
                 image, "/sdk/dotnet", "/generator/SkiaSharpGenerator.dll", "generate",
                 "--root", f"/inputs/{root.relative_to(inputs)}",
                 "--config", f"/config/{config}", "--output", f"/results/{dest.name}"],
                stdout=log, stderr=subprocess.STDOUT, check=True,
            )

        return run_check(inputs, output, generate=generate)
