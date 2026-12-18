#!/usr/bin/env python3
"""Collect mechanical review evidence from two pinned PR heads without checking them out."""
import argparse
import json
import sys
from datetime import datetime, timezone
from pathlib import Path

import check_companion
import check_deps
import check_source
from common import SHA, eprint, git
from pair_inputs import preflight, resolve_pair
from prepare_bindings import check_pinned_bindings

INCOMPLETE = "Review incomplete: stop here; do not annotate or finalize partial evidence."


def parse_args(argv=None):
    parser = argparse.ArgumentParser(description="Run all mechanical checks for a Skia sync review.")
    parser.add_argument("--skia-pr", type=int, required=True, help="dotnet/skia PR number")
    parser.add_argument("--skiasharp-pr", type=int, required=True, help="dotnet/SkiaSharp PR number")
    parser.add_argument("--milestone", type=int, required=True, help="target Chrome milestone, e.g. 160")
    parser.add_argument("--skia-head", required=True, help="pinned dotnet/skia head SHA")
    parser.add_argument("--skiasharp-head", required=True, help="pinned dotnet/SkiaSharp head SHA")
    parser.add_argument("--output-dir", required=True, type=Path)
    parser.add_argument("--local", action="store_true",
                        help="run the trusted generator on this host instead of a sandboxed container")
    args = parser.parse_args(argv)
    if not (SHA.fullmatch(args.skia_head) and SHA.fullmatch(args.skiasharp_head)):
        parser.error("pinned reviews require two full head SHAs")
    return args


def run_checks(repo_root, skia_root, pair, output_dir, *, local):
    """Run every check; a failing check becomes an ERROR section instead of stopping the others."""
    shas = pair["shas"]
    checks = {
        "generatedFiles": ("Generated files", lambda: check_pinned_bindings(
            repo_root, skia_root, shas["companionBase"], shas["companionHead"], shas["prHead"],
            output_dir, local=local)),
        "sourceIntegrity": ("Source integrity", lambda: check_source.run_check(
            skia_root, shas["oldUpstream"], shas["upstream"], shas["base"], shas["prHead"], output_dir)),
        "depsAudit": ("DEPS audit", lambda: check_deps.run_check(
            skia_root, shas["base"], shas["prHead"], shas["upstream"], output_dir)),
        "companionPr": ("Companion PR", lambda: check_companion.run_check(
            repo_root, shas["companionBase"], shas["companionHead"], output_dir)),
    }
    results, errors = {}, []
    for key, (label, run) in checks.items():
        eprint(f"═══ {label} ═══")
        try:
            results[key] = run()
            if "generatorError" in results[key]:
                raise RuntimeError(results[key]["generatorError"])
        except Exception as exc:  # each check reports its own failure; the review stays incomplete
            eprint(f"   ❌ {label} failed: {exc}")
            errors.append(f"{label}: {exc}")
            results[key] = {"status": "ERROR", "error": str(exc)}
    source = results.pop("sourceIntegrity")
    for key in ("upstreamIntegrity", "interopIntegrity"):
        results[key] = source if source.get("status") == "ERROR" else source[key]
    return results, errors


def raw_results(pair, numbers, results, output_dir):
    skia = pair["skia"]
    return {
        "meta": {
            "skiaPrNumber": numbers[0], "skiasharpPrNumber": numbers[1],
            "prTitle": skia["title"], "prState": skia["state"], "prAuthor": skia["author"]["login"],
            "oldUpstreamBranch": pair["oldUpstreamBranch"], "upstreamBranch": pair["upstreamBranch"],
            "shas": pair["shas"],
            "analyzedAt": datetime.now(timezone.utc).isoformat(),
            "outputDir": str(output_dir),
        },
        "generatedFiles": results["generatedFiles"],
        "upstreamIntegrity": results["upstreamIntegrity"],
        "interopIntegrity": results["interopIntegrity"],
        "depsAudit": results["depsAudit"],
        "companionPr": {"prNumber": numbers[1], **results["companionPr"]},
    }


def main(argv=None):
    args = parse_args(argv)
    repo_root = Path(git(["rev-parse", "--show-toplevel"], Path.cwd()).strip())
    skia_root = repo_root / "externals" / "skia"
    preflight(repo_root, skia_root)
    pair = resolve_pair(repo_root, skia_root, args.skia_pr, args.skiasharp_pr, args.milestone,
                        args.skia_head, args.skiasharp_head, local=args.local)
    if pair is None:
        eprint("❌ The requested heads no longer identify an open PR pair; review the current heads instead.")
        return 1

    args.output_dir.mkdir(parents=True, exist_ok=True)
    eprint(f"   Output: {args.output_dir}")
    results, errors = run_checks(repo_root, skia_root, pair, args.output_dir, local=args.local)
    path = args.output_dir / "raw-results.json"
    report = raw_results(pair, (args.skia_pr, args.skiasharp_pr), results, args.output_dir)
    path.write_text(json.dumps(report, indent=2))

    eprint("═══ Summary ═══")
    for key in ("generatedFiles", "upstreamIntegrity", "interopIntegrity", "depsAudit", "companionPr"):
        eprint(f"  {key}: {report[key]['status']}")
    eprint(f"Raw results: {path}")
    if errors:
        eprint(f"⚠️  {len(errors)} check(s) failed:")
        for error in errors:
            eprint(f"   • {error}")
        eprint(INCOMPLETE)
        return 1
    eprint("Next: read raw-results.json, write the reviewer notes, then finalize.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
