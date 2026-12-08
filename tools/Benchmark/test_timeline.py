"""Tests of timeline.py on a small fake archive in the shape a run writes (run-timeline.json, llm-calls.json)."""
import io
import json
import tempfile
import unittest
import zipfile
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

import timeline

TIMELINE = {
    "Calls": 4, "StartedUtc": "2026-12-08T10:00:00.000Z", "EndedUtc": "2026-12-08T10:05:00.000Z",
    "SpanMs": 300000, "ModelBusyMs": 200000, "NoModelMs": 100000, "MostAtOnce": 2, "CriticalPathMs": 300000,
    "Stages": [
        {"Stage": "screening", "Calls": 2, "OffsetMs": 0, "WallMs": 60000, "BusyMs": 60000, "CallMs": 90000,
         "MostAtOnce": 2, "CriticalMs": 60000},
        {"Stage": "discussion", "Calls": 2, "OffsetMs": 160000, "WallMs": 140000, "BusyMs": 140000,
         "CallMs": 140000, "MostAtOnce": 1, "CriticalMs": 140000, "SendBacks": 1,
         "Efforts": ["mistral-large: low"]},
    ],
    "CriticalPath": [{"Stage": "screening", "Calls": 1, "CallMs": 60000, "WaitMs": 0},
                     {"Stage": "discussion", "Calls": 2, "CallMs": 140000, "WaitMs": 100000}],
}


def call(stage, start, end):
    return {"Stage": stage, "StartedUtc": f"2026-12-08 10:{start} UTC", "EndedUtc": f"2026-12-08 10:{end} UTC"}


CALLS = {"RunSettings": {}, "Calls": [
    call("screening", "00:00.000", "01:00.000"), call("screening", "00:10.000", "00:40.000"),
    call("discussion", "02:40.000", "04:00.000"), call("discussion", "04:00.000", "05:00.000"),
    {"Stage": "unfinished", "StartedUtc": "2026-12-08 10:01:30.000 UTC"},
]}

LEDGER = {"MemoryReadings": [{"Step": "screening", "Utc": "2026-12-08T10:00:00.0000001Z"},
                             {"Step": "chaining", "Utc": "2026-12-08T10:01:20Z"},
                             {"Step": "extraction", "Utc": "2026-12-08T10:02:40Z"},
                             {"Step": "extraction", "Utc": "2026-12-08T10:03:00Z"}]}


class TimelineTests(unittest.TestCase):
    def archive(self, folder, files):
        path = Path(folder) / "run.zip"
        with zipfile.ZipFile(path, "w") as z:
            for name, data in files.items():
                z.writestr(f"run-1/{name}", json.dumps(data))
        return path

    def test_gaps_list_the_stretches_without_a_model_call(self):
        self.assertEqual(timeline.gaps(CALLS["Calls"], 30000), [(60000, 100000, "screening", "discussion")])
        self.assertEqual(timeline.gaps(CALLS["Calls"], 120000), [])
        self.assertEqual(timeline.gaps([], 0), [])

    def test_instants_are_read_in_both_formats(self):
        a = timeline.parse("2026-12-08 13:50:41.328 UTC")
        self.assertEqual(a, timeline.parse("2026-12-08T13:50:41.328Z"))
        self.assertIsNone(timeline.parse("not a time"))

    def test_an_archive_prints_its_stages_critical_path_and_gaps(self):
        with tempfile.TemporaryDirectory() as folder:
            path = self.archive(folder, {"run-timeline.json": TIMELINE, "llm-calls.json": CALLS,
                                         "transparent-process.json": LEDGER})
            out = io.StringIO()
            with redirect_stdout(out):
                self.assertEqual(timeline.main([str(path)]), 0)
        text = out.getvalue()
        self.assertIn("Span 5:00, a model call running 3:20, none running 1:40, at most 2 calls at once.", text)
        discussion = next(l for l in text.splitlines() if l.startswith("discussion") and "low" in l)
        self.assertEqual(discussion.split()[1:], ["2", "2:40", "2:20", "2:20", "2:20", "1", "2:20", "1",
                                                  "mistral-large:", "low"])
        path_rows = text.split("set the run's length:")[1].split("Steps of")[0].split()
        self.assertEqual(path_rows[-8:], ["screening", "1", "1:00", "0:00", "discussion", "2", "2:20", "1:40"])
        steps = text.split("timed from the first model call:")[1].split("Gaps")[0].split()
        self.assertEqual(steps[-9:], ["screening", "0:00", "1:20", "chaining", "1:20", "1:20", "extraction", "2:40",
                                      "2:20"])
        gap = text.splitlines()[-1].split()
        self.assertEqual(gap, ["1:00", "1:40", "screening", "discussion", "screening,", "chaining"])

    def test_a_run_folder_without_a_call_log_says_so(self):
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "run-timeline.json").write_text(json.dumps(TIMELINE), encoding="utf-8")
            out = io.StringIO()
            with redirect_stdout(out):
                self.assertEqual(timeline.main([folder]), 0)
        self.assertIn("no llm-calls.json", out.getvalue())
        self.assertNotIn("Steps of the run", out.getvalue())

    def test_an_archive_without_a_timeline_fails_with_a_reason(self):
        with tempfile.TemporaryDirectory() as folder:
            path = self.archive(folder, {"llm-calls.json": CALLS})
            err = io.StringIO()
            with redirect_stderr(err):
                self.assertEqual(timeline.main([str(path)]), 1)
        self.assertIn("has no run-timeline.json", err.getvalue())


if __name__ == "__main__":
    unittest.main()
