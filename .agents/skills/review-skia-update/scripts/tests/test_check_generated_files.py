import sys
import tempfile
from pathlib import Path
from unittest import TestCase, main

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from check_generated_files import PROJECTS, run_check


class GeneratedFilesTests(TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.repo = Path(temporary.name, "repo")
        self.output = Path(temporary.name, "output")
        for _, _, project in PROJECTS:
            generated = self.repo / "binding" / project / "Generated"
            generated.mkdir(parents=True)
            (generated / "Api.generated.cs").write_text("/// preserved\ncode\n")

    def test_seeds_documentation_and_passes_identical_trees(self):
        def generate(config, root, output, log):
            self.assertEqual("/// preserved\ncode\n", (output / "Api.generated.cs").read_text())

        result = run_check(self.repo, self.output, generate)

        self.assertEqual("PASS", result["status"])
        self.assertEqual(len(PROJECTS), len(result["checked"]))

    def test_reports_regenerated_differences(self):
        def generate(config, root, output, log):
            (output / "Api.generated.cs").write_text("/// preserved\nnew code\n")
            (output / "Extra.generated.cs").write_text("")

        result = run_check(self.repo, self.output, generate)

        self.assertEqual("FAIL", result["status"])
        self.assertIn("modified: Api.generated.cs", result["mismatches"][0]["diffSummary"])
        self.assertIn("added: Extra.generated.cs", result["mismatches"][0]["diffSummary"])

    def test_reports_generator_errors(self):
        def generate(config, root, output, log):
            raise RuntimeError("boom")

        result = run_check(self.repo, self.output, generate)

        self.assertEqual("FAIL", result["status"])
        self.assertIn("boom", result["generatorError"])


if __name__ == "__main__":
    main()
