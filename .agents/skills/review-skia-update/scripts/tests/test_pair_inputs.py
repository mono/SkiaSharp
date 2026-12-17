import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from pair_inputs import upstream_pin  # noqa: E402

COMMIT = "5e3eff0d7fc48e7eeb2d6da3750671d3712551b3"


def manifest(*skia_entries):
    other = {"component": {"other": {"name": "other", "version": "1"}}}
    return {"registrations": [other, *skia_entries]}


def skia(**fields):
    return {"component": {"other": {"name": "skia", "version": "chrome/m160"}}, **fields}


class UpstreamPinTests(unittest.TestCase):
    def test_reads_the_recorded_skia_pin(self):
        pin = upstream_pin(manifest(skia(upstream_ref="chrome/m160", upstream_merge_commit=COMMIT)))
        self.assertEqual(("chrome/m160", "chrome/m160", COMMIT), pin)

    def test_rejects_manifests_without_an_upstream_ref(self):
        # Releases before 4.156 did not record upstream_ref and are not reviewable.
        with self.assertRaisesRegex(ValueError, "4.156"):
            upstream_pin(manifest(skia(upstream_merge_commit=COMMIT)))

    def test_rejects_an_ambiguous_skia_registration(self):
        entry = skia(upstream_ref="main", upstream_merge_commit=COMMIT)
        with self.assertRaisesRegex(ValueError, "exactly once"):
            upstream_pin(manifest(entry, entry))


if __name__ == "__main__":
    unittest.main()
