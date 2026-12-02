"""Exercise target selection and committed-diff guards in a disposable Git repo."""

import json
from pathlib import Path
import subprocess
import tempfile
import unittest

from toolchain import PROPS, VARIABLES, current_tfm, guard, select


class ToolchainTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.repo = self.root / "repo"
        self.repo.mkdir()
        self.git("init", "--initial-branch=main")
        self.git("config", "user.name", "Toolchain Test")
        self.git("config", "user.email", "test@example.invalid")
        self.write("global.json", json.dumps({
            "sdk": {"version": "10.0.203", "rollForward": "latestPatch"},
            "tools": {"dotnet": "10.0.203"},
        }))
        self.write(VARIABLES, "variables:\n  DOTNET_VERSION: '10.0.203'\n"
                   "  DOTNET_WORKLOAD_VERSION: '10.0.202'\n  SKIASHARP_VERSION: 4.150.0\n")
        self.write(PROPS, "<Project><PropertyGroup><TFMCurrent>net10.0</TFMCurrent></PropertyGroup></Project>")
        self.write("sample.csproj", '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                   '<TargetFramework>$(TFMCurrent)</TargetFramework></PropertyGroup></Project>')
        self.commit()
        self.base = self.git("rev-parse", "HEAD").strip()

    def git(self, *args):
        return subprocess.check_output(
            ["git", "-C", str(self.repo), *args], text=True, stderr=subprocess.PIPE,
        )

    def write(self, name, text):
        path = self.repo / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def commit(self):
        self.git("add", ".")
        self.git("commit", "--allow-empty", "-m", "Fixture")

    def test_select_reads_exact_base_without_changing_main_checkout(self):
        self.write("global.json", '{"sdk":{"version":"11.0.100"},"tools":{"dotnet":"11.0.100"}}')
        self.write(VARIABLES, "variables:\n  DOTNET_VERSION: '11.0.100'\n  DOTNET_WORKLOAD_VERSION: '11.0.100.1'\n")
        self.write(PROPS, "<Project><PropertyGroup><TFMCurrent>net11.0</TFMCurrent></PropertyGroup>"
                   "<PropertyGroup Condition=\"'$(UsePreviewTFM)' == 'true'\">"
                   "<TFMCurrent>net12.0</TFMCurrent></PropertyGroup></Project>")
        self.commit()
        status = self.git("status", "--porcelain")
        for ref, expected in (
            (self.base, {"sdk": "10.0.203", "workload": "10.0.202", "tfm": "net10.0"}),
            ("HEAD", {"sdk": "11.0.100", "workload": "11.0.100.1", "tfm": "net11.0"}),
        ):
            with self.subTest(ref=ref):
                output = self.root / expected["tfm"]
                self.assertEqual(expected, select(self.repo, ref, output))
                self.assertEqual(json.loads(self.git("show", f"{ref}:global.json")),
                                 json.loads((output / "global.json").read_text()))
        self.assertEqual(status, self.git("status", "--porcelain"))
        self.assertEqual("11.0.100", json.loads((self.repo / "global.json").read_text())["sdk"]["version"])

    def test_select_rejects_mismatched_sdk_and_bootstrap_pins(self):
        self.write("global.json", '{"sdk":{"version":"10.0.203"},"tools":{"dotnet":"11.0.100"}}')
        self.commit()
        with self.assertRaisesRegex(ValueError, "must agree"):
            select(self.repo, "HEAD", self.root / "selected")

    def test_select_reads_yaml_scalars_and_rejects_a_different_ci_sdk(self):
        self.write(VARIABLES, 'variables:\n    DOTNET_VERSION: "10.0.203" # CI SDK\n'
                   '    DOTNET_WORKLOAD_VERSION: >-\n      10.0.202\n')
        self.commit()
        self.assertEqual("10.0.202", select(self.repo, "HEAD", self.root / "selected")["workload"])
        self.write(VARIABLES, "variables:\n  DOTNET_VERSION: '11.0.100'\n  DOTNET_WORKLOAD_VERSION: '10.0.202'\n")
        self.commit()
        with self.assertRaisesRegex(ValueError, "CI DOTNET_VERSION must agree"):
            select(self.repo, "HEAD", self.root / "selected")

    def test_current_tfm_rejects_missing_conditional_only_or_ambiguous_values(self):
        for body in (
            "", "<PropertyGroup><TFMCurrent>$(Other)</TFMCurrent></PropertyGroup>",
            '<PropertyGroup Condition="true"><TFMCurrent>net12.0</TFMCurrent></PropertyGroup>',
            '<PropertyGroup><TFMCurrent Condition="true">net12.0</TFMCurrent></PropertyGroup>',
            "<PropertyGroup><TFMCurrent>net10.0</TFMCurrent><TFMCurrent>net11.0</TFMCurrent></PropertyGroup>",
        ):
            with self.subTest(body=body), self.assertRaises(ValueError):
                current_tfm(f"<Project>{body}</Project>")

    def test_guard_blocks_committed_toolchain_changes_not_just_dirty_worktrees(self):
        cases = (
            ("global.json", '{"sdk":{"version":"11.0.100"}}'),
            (PROPS, "<Project><PropertyGroup><TFMCurrent>net11.0</TFMCurrent></PropertyGroup></Project>"),
            (VARIABLES, "variables:\n  DOTNET_WORKLOAD_VERSION: '11.0.100.1'\n"),
            ("sample.csproj", '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
             '<TargetFrameworks>net11.0;net12.0</TargetFrameworks></PropertyGroup></Project>'),
            ("sample.csproj", '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
             '<UsePreviewTFM>true</UsePreviewTFM></PropertyGroup></Project>'),
            ("new.targets", '<Project><PropertyGroup><NETCoreSdkVersion>11.0.100</NETCoreSdkVersion>'
             '<WorkloadVersion>11.0.100.1</WorkloadVersion></PropertyGroup></Project>'),
            (PROPS, "<Project><PropertyGroup><TFMCurrent>net10.0</TFMCurrent>"
             "<TPVAndroidCurrent>36.0</TPVAndroidCurrent></PropertyGroup></Project>"),
            ("sample.csproj", '<Project Sdk="Microsoft.NET.Sdk">'
             '<Import Project="override.targets"/></Project>'),
        )
        for name, text in cases:
            with self.subTest(path=name):
                previous = self.git("rev-parse", "HEAD").strip()
                self.write(name, text)
                self.commit()
                with self.assertRaisesRegex(ValueError, "explicit review"):
                    guard(self.repo, previous)

    def test_guard_detects_condition_changes_and_removed_toolchain_files(self):
        self.write(PROPS, '<Project><PropertyGroup Condition="true"><TFMCurrent>net10.0</TFMCurrent>'
                   '</PropertyGroup></Project>')
        self.commit()
        with self.assertRaisesRegex(ValueError, PROPS):
            guard(self.repo, self.base)
        previous = self.git("rev-parse", "HEAD").strip()
        (self.repo / "global.json").unlink()
        self.commit()
        with self.assertRaisesRegex(ValueError, "global.json"):
            guard(self.repo, previous)

    def test_guard_detects_indirect_platform_and_import_condition_changes(self):
        for before, after in (
            ("<TPVAndroidCurrent>37.0</TPVAndroidCurrent>",
             "<TPVAndroidCurrent>36.0</TPVAndroidCurrent>"),
            ('<Import Project="common.targets" Condition="true"/>',
             '<Import Project="common.targets" Condition="false"/>'),
        ):
            with self.subTest(before=before):
                self.write("indirect.props", f"<Project><PropertyGroup>{before}</PropertyGroup></Project>")
                self.commit()
                base = self.git("rev-parse", "HEAD").strip()
                self.write("indirect.props", f"<Project><PropertyGroup>{after}</PropertyGroup></Project>")
                self.commit()
                with self.assertRaisesRegex(ValueError, "indirect.props"):
                    guard(self.repo, base)

    def test_guard_allows_genuine_project_adaptation_and_version_metadata(self):
        self.write("sample.csproj", '<Project Sdk="Microsoft.NET.Sdk">\n<PropertyGroup>\n'
                   '<TargetFramework>$(TFMCurrent)</TargetFramework>\n'
                   '<AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>\n'
                   '<ItemGroup><PackageReference Include="Example" Version="2.0"/></ItemGroup></Project>')
        self.write(VARIABLES, "variables:\n  DOTNET_VERSION: '10.0.203'\n"
                   "  DOTNET_WORKLOAD_VERSION: '10.0.202'\n  SKIASHARP_VERSION: 4.151.0\n")
        self.commit()
        guard(self.repo, self.base)
        # A temporary edit that is restored before committing is not a net product change.
        self.write("global.json", '{"sdk":{"version":"11.0.100"}}')
        guard(self.repo, self.base)


if __name__ == "__main__":
    unittest.main()
