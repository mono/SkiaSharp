"""Check the aw-data ai-triage index builder offline."""

import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[1] / "build-ai-triage-index.py"


def write(root, number, data):
    path = root / str(number) / "triage.json"
    path.parent.mkdir(parents=True)
    path.write_text(json.dumps(data), "utf-8")


class BuildAiTriageIndexTests(unittest.TestCase):
    def test_index_summarizes_reports_and_keeps_known_titles(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "ai-triage"
            incoming = Path(temp) / "artifact"
            write(root, 12, {
                "meta": {"schemaVersion": "1.0", "number": 12, "analyzedAt": "2026-11-05T04:00:00Z"},
                "classification": {
                    "type": {"value": "type/bug", "confidence": 0.9},
                    "area": {"value": "area/SkiaSharp", "confidence": 0.9},
                    "platforms": ["os/Linux"],
                },
                "evidence": {"bugSignals": {"severity": "high"}},
            })
            write(incoming, 3, {
                "meta": {"schemaVersion": "1.0", "number": 3, "analyzedAt": "2026-11-04T04:00:00Z"},
                "classification": {"type": {"value": "type/feature-request"}, "area": {"value": "area/Build"}},
            })
            (root / "index.json").write_text(json.dumps({"issues": [{"number": 12, "title": "Crash"}]}), "utf-8")

            subprocess.run(
                [sys.executable, str(SCRIPT), str(root), "--incoming", str(incoming), "--no-fetch"],
                check=True, capture_output=True,
            )

            self.assertEqual((incoming / "3/triage.json").read_bytes(), (root / "3/triage.json").read_bytes())
            index = json.loads((root / "index.json").read_text("utf-8"))
            self.assertEqual(2, index["count"])
            self.assertEqual([3, 12], [i["number"] for i in index["issues"]])
            self.assertEqual({
                "number": 12, "title": "Crash", "type": "type/bug", "area": "area/SkiaSharp",
                "severity": "high", "platforms": ["os/Linux"],
                "analyzedAt": "2026-11-05T04:00:00Z", "schemaVersion": "1.0",
            }, index["issues"][1])
            self.assertIsNone(index["issues"][0]["title"])
            self.assertIsNone(index["issues"][0]["severity"])


if __name__ == "__main__":
    unittest.main()
