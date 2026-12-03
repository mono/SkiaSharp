#!/usr/bin/env python3
"""Run the unfiltered console test solution and record the actual test result."""

from validation_common import argument_parser, current_tfm, run_validation, validation_paths


def main() -> int:
    parser = argument_parser(__doc__)
    args = parser.parse_args()
    repo_root, _ = validation_paths(parser, args)
    tfm = current_tfm(repo_root)
    return run_validation("tests", parser, args, [
        ["dotnet", "test", "tests/SkiaSharp.Tests.Console.slnx", f"-p:TargetFramework={tfm}", f"-p:TargetFrameworks={tfm}"],
    ])


if __name__ == "__main__":
    raise SystemExit(main())
