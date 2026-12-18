import sys
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import run_review  # noqa: E402

PAIR = {"shas": dict.fromkeys(
    ("companionBase", "companionHead", "prHead", "oldUpstream", "upstream", "base"), "0" * 40)}


def run(source=None, deps=None):
    passed = {"status": "PASS"}
    with mock.patch.object(run_review, "check_pinned_bindings", return_value=passed), \
            mock.patch.object(run_review.check_source, "run_check", side_effect=source), \
            mock.patch.object(run_review.check_deps, "run_check", side_effect=deps,
                              return_value=passed), \
            mock.patch.object(run_review.check_companion, "run_check", return_value=passed), \
            mock.patch.object(run_review, "eprint"):
        return run_review.run_checks(Path("."), Path("."), PAIR, Path("."), local=True)


class RunChecksTests(unittest.TestCase):
    def test_splits_source_integrity_into_upstream_and_interop_sections(self):
        sections = {"upstreamIntegrity": {"status": "PASS"}, "interopIntegrity": {"status": "FAIL"}}
        results, errors = run(source=lambda *_: sections)
        self.assertEqual([], errors)
        self.assertEqual(sections["upstreamIntegrity"], results["upstreamIntegrity"])
        self.assertEqual(sections["interopIntegrity"], results["interopIntegrity"])
        self.assertNotIn("sourceIntegrity", results)

    def test_a_failing_check_becomes_an_error_section_without_stopping_the_others(self):
        results, errors = run(source=RuntimeError("archive refused"), deps=RuntimeError("bad DEPS"))
        self.assertEqual(2, len(errors))
        for key in ("upstreamIntegrity", "interopIntegrity", "depsAudit"):
            self.assertEqual("ERROR", results[key]["status"])
        self.assertEqual("PASS", results["companionPr"]["status"])


if __name__ == "__main__":
    unittest.main()
