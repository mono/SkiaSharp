"""Compare checked-in generated binding trees with a fresh, isolated generation."""
import filecmp
import shutil
from pathlib import Path

# (generator config, native source root, binding project)
PROJECTS = (
    ("libSkiaSharp.json", "externals/skia", "SkiaSharp"),
    ("libSkiaSharp.Skottie.json", "externals/skia", "SkiaSharp.Skottie"),
    ("libSkiaSharp.SceneGraph.json", "externals/skia", "SkiaSharp.SceneGraph"),
    ("libSkiaSharp.Resources.json", "externals/skia", "SkiaSharp.Resources"),
    ("libHarfBuzzSharp.json", "externals/skia/third_party/externals/harfbuzz", "HarfBuzzSharp"),
)


def compare_trees(expected, actual):
    comparison = filecmp.dircmp(expected, actual)
    differences = [
        *(f"deleted: {path}" for path in comparison.left_only),
        *(f"added: {path}" for path in comparison.right_only),
        *(f"modified: {path}" for path in comparison.common_files
          if not filecmp.cmp(expected / path, actual / path, shallow=False)),
    ]
    for directory in comparison.common_dirs:
        differences.extend(f"{directory}/{difference}"
                           for difference in compare_trees(expected / directory, actual / directory))
    return differences


def run_check(repo_root, output_dir, generate):
    """``generate(config, source_root, output, log)`` regenerates one project's tree."""
    repo_root, output_dir = Path(repo_root), Path(output_dir)
    generated_root = output_dir / "generated"
    if generated_root.exists():
        shutil.rmtree(generated_root)
    generated_root.mkdir(parents=True)
    log_path = output_dir / "generator-output.log"

    checked, mismatches = [], []
    with log_path.open("w") as log:
        for config, source_root, project in PROJECTS:
            expected = repo_root / "binding" / project / "Generated"
            actual = generated_root / project
            # Seed the output: the generator carries XML docs forward from it.
            shutil.copytree(expected, actual)
            try:
                generate(config, repo_root / source_root, actual, log)
            except Exception as error:
                return {"status": "FAIL", "checked": [], "mismatches": [],
                        "generatorError": f"{project}: {error}", "generatorLog": str(log_path)}
            name = str(expected.relative_to(repo_root))
            checked.append(name)
            if differences := compare_trees(expected, actual):
                mismatches.append({"file": name, "diffSummary": "\n".join(differences[:100])})

    return {"status": "FAIL" if mismatches else "PASS", "checked": checked,
            "mismatches": mismatches, "generatorLog": str(log_path)}
