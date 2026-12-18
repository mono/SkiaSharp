import sys
import tempfile
from pathlib import Path
from unittest import TestCase, main, mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import check_companion as CHECK_COMPANION


class GeneratedDocumentationChangeTests(TestCase):
    def run_check(self, name_status: str, diff: str):
        calls = []

        def git_run(args, cwd):
            calls.append(args)
            if args[0] == "merge-base":
                return "base"
            if args[:2] == ["diff", "--name-status"]:
                return name_status
            return diff

        with tempfile.TemporaryDirectory() as output, \
                mock.patch.object(CHECK_COMPANION, "git", side_effect=git_run):
            result = CHECK_COMPANION.run_check(
                repo_root="/repo",
                base_ref="origin/main",
                pr_ref="head",
                output_dir=output,
            )
        return result, calls

    def test_includes_documentation_changes_for_all_generated_statuses(self):
        statuses = {
            "M\tbinding/Changed.generated.cs": "binding/Changed.generated.cs",
            "A\tbinding/Added.generated.cs": "binding/Added.generated.cs",
            "R100\tbinding/Old.generated.cs\tbinding/Renamed.generated.cs":
                "binding/Renamed.generated.cs",
            "C100\tbinding/Old.generated.cs\tbinding/Copied.generated.cs":
                "binding/Copied.generated.cs",
        }

        for name_status, path in statuses.items():
            with self.subTest(name_status=name_status):
                result, _ = self.run_check(name_status, "+/// <summary>Changed.</summary>\n")
                reviewed = result["added"] + result["changed"]
                self.assertEqual([path], [entry["path"] for entry in reviewed])

    def test_skips_generated_code_changes_without_documentation(self):
        result, _ = self.run_check(
            "M\tbinding/SkiaSharp/Generated/SkiaApi.generated.cs",
            "+public static extern void Changed();\n",
        )

        self.assertEqual("PASS", result["status"])
        self.assertEqual(1, result["unchanged"])

    def test_reviews_generated_names_outside_the_verified_trees(self):
        result, _ = self.run_check(
            "A\tbinding/SkiaSharp/Injected.generated.cs",
            "+public static extern void Injected();\n",
        )

        self.assertEqual(["binding/SkiaSharp/Injected.generated.cs"],
                         [entry["path"] for entry in result["added"]])

    def test_reviews_deletions(self):
        result, _ = self.run_check("D\tbinding/SkiaSharp/SKFoo.cs", "-public class SKFoo {}\n")

        self.assertEqual("REVIEW_REQUIRED", result["status"])
        self.assertEqual(["binding/SkiaSharp/SKFoo.cs"], [entry["path"] for entry in result["removed"]])

    def test_uses_both_paths_when_reviewing_a_renamed_generated_file(self):
        result, calls = self.run_check(
            "R100\tbinding/Old.generated.cs\tbinding/Renamed.generated.cs",
            "+/// <summary>Renamed.</summary>\n",
        )

        self.assertEqual("binding/Renamed.generated.cs", result["changed"][0]["path"])
        diffs = [call for call in calls if call[:2] == ["diff", "base..head"]]
        self.assertTrue(diffs)
        self.assertTrue(all(call[-2:] == [
            "binding/Old.generated.cs",
            "binding/Renamed.generated.cs",
        ] for call in diffs))


if __name__ == "__main__":
    main()
