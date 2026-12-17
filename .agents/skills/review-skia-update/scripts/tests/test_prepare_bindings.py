import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from prepare_bindings import input_dirs, unpack

REPO = Path(__file__).resolve().parents[5]


def commit(root):
    for args in (["init", "-q"], ["add", "-A"],
                 ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "x"]):
        subprocess.run(["git", "-C", str(root), *args], check=True)
    return subprocess.check_output(["git", "-C", str(root), "rev-parse", "HEAD"], text=True).strip()


class PrepareBindingsTests(unittest.TestCase):
    def test_inputs_come_from_trusted_configs(self):
        head = subprocess.check_output(["git", "-C", str(REPO), "rev-parse", "HEAD"], text=True).strip()
        self.assertEqual(["include/c", "include/xamarin", "src/c", "src/xamarin"],
                         input_dirs(REPO, head, "externals/skia"))
        self.assertEqual(["src"], input_dirs(
            REPO, head, "externals/skia/third_party/externals/harfbuzz"))

    def test_links_are_rejected_only_inside_inputs(self):
        with tempfile.TemporaryDirectory() as work:
            skia = Path(work, "skia")
            (skia / "include/c").mkdir(parents=True)
            (skia / "include/c/sk_types.h").write_text("int x;\n")
            (skia / "src/ports").mkdir(parents=True)
            os.symlink("../../missing/Cargo.toml", skia / "src/ports/Cargo.toml")
            sha = commit(skia)
            unpack(skia, sha, Path(work, "ok"), "include/c")
            self.assertTrue(Path(work, "ok/include/c/sk_types.h").is_file())
            with self.assertRaisesRegex(ValueError, "Unsupported archived entry"):
                unpack(skia, sha, Path(work, "bad"), "src")


if __name__ == "__main__":
    unittest.main()
