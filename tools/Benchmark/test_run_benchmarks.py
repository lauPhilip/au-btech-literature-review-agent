"""Tests of run_benchmarks.py against a fake TraceableAI on this machine: no network, no model, no real token."""
import io
import json
import tempfile
import threading
import unittest
from contextlib import redirect_stderr, redirect_stdout
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

import run_benchmarks
import test_compare

TOKEN = "dev-TOKEN-test-not-a-real-one"


class FakeSite:
    """Answers the start, status and archive calls as the real site does, and keeps what it was sent."""

    def __init__(self, archive_bytes, stages=("Screening", "Complete")):
        self.archive_bytes, self.stages = archive_bytes, list(stages)
        self.started, self.looks, self.headers, self.events = [], {}, [], []
        site = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def answer(self, status, body, kind="application/json"):
                self.send_response(status)
                self.send_header("Content-Type", kind)
                self.end_headers()
                self.wfile.write(body)

            def do_POST(self):
                site.headers.append(dict(self.headers))
                body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                if self.headers.get("X-Dev-Token") != TOKEN:
                    return self.answer(401, b'{"detail":"Send your own Mistral API key in the X-Mistral-Key header."}')
                run_id = f"00000000-0000-0000-0000-{len(site.started):012d}"
                site.started.append(body)
                site.events.append(("start", run_id))
                self.answer(202, json.dumps({"id": run_id}).encode())

            def do_GET(self):
                site.headers.append(dict(self.headers))
                if self.path.endswith("/archive"):
                    return self.answer(200, site.archive_bytes, "application/zip")
                run_id = self.path.rsplit("/", 1)[1]
                look = site.looks[run_id] = site.looks.get(run_id, -1) + 1
                stage = site.stages[min(look, len(site.stages) - 1)]
                site.events.append((stage, run_id))
                self.answer(200, json.dumps({"id": run_id, "stage": stage}).encode())

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.url = f"http://127.0.0.1:{self.server.server_address[1]}"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def close(self):
        self.server.shutdown()
        self.server.server_close()


class RunBenchmarksTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.out = Path(self.folder.name) / "out"
        archive_bytes = test_compare.write_archive(self.folder.name).read_bytes()
        self.site = FakeSite(archive_bytes)

    def tearDown(self):
        self.site.close()
        self.folder.cleanup()

    def run_script(self, *args, environ=None, site=None):
        stdout, stderr = io.StringIO(), io.StringIO()
        argv = ["--site", site or self.site.url, "--out", str(self.out), "--poll", "0", *args]
        with redirect_stdout(stdout), redirect_stderr(stderr):
            code = run_benchmarks.main(argv, environ={} if environ is None else environ, sleep=lambda _: None)
        return code, stdout.getvalue(), stderr.getvalue()

    def test_the_inputs_name_a_review_file_and_the_required_fields_for_every_run(self):
        runs = run_benchmarks.load_inputs()
        self.assertEqual(["tasarsu", "razaq", "elattar", "kozak"], [r["name"] for r in runs])
        for run in runs:
            self.assertTrue((run_benchmarks.INPUTS.parent / run["review"]).is_file(), run["review"])
            self.assertTrue(run["body"]["searchWords"] and run["body"]["inclusion"])
            self.assertEqual(50, run["body"]["maxResultsPerSource"])
            self.assertEqual(6, len(run["body"]["databases"]))
            self.assertLessEqual(len(run["body"]["researchQuestions"]), 4)

    def test_starts_waits_fetches_and_compares_with_the_token_in_the_header_only(self):
        code, out, err = self.run_script("--only", "kozak,razaq", "--at-once", "1",
                                         environ={run_benchmarks.TOKEN_VARIABLE: TOKEN})
        self.assertEqual(0, code, err)
        first, second = "00000000-0000-0000-0000-000000000000", "00000000-0000-0000-0000-000000000001"
        self.assertLess(self.site.events.index(("Complete", first)), self.site.events.index(("start", second)))
        self.assertEqual(["economic feasibility and farmers' adoption of battery electric tractors",
                          "large language models and knowledge graphs for fault diagnosis in industry"],
                         [b["searchWords"] for b in self.site.started])
        self.assertTrue(all(b["dualScreening"] and b["visualSummary"] == "concept-map" for b in self.site.started))
        self.assertTrue(all(not h.get("X-Dev-Token") for h in self.site.headers if "Content-Length" not in h))
        self.assertIn("| kozak | 00000000 | Complete |", out)
        self.assertEqual(4, len(list(self.out.iterdir())))
        self.assertNotIn(TOKEN, out + err)

    def test_without_the_token_nothing_is_sent(self):
        code, _, err = self.run_script("--only", "kozak")
        self.assertEqual(2, code)
        self.assertIn(run_benchmarks.TOKEN_VARIABLE, err)
        self.assertEqual([], self.site.headers)

    def test_with_the_token_from_the_network_the_script_sends_and_reads_none(self):
        code, _, err = self.run_script("--only", "kozak", "--token-from-network",
                                       environ={run_benchmarks.TOKEN_VARIABLE: TOKEN})
        self.assertEqual(2, code)
        self.assertIn("network secret", err)
        self.assertEqual(1, len(self.site.headers))
        self.assertNotIn("X-Dev-Token", self.site.headers[0])
        self.assertNotIn(TOKEN, err)

    def test_a_refused_token_stops_with_the_sites_reason_and_never_prints_the_token(self):
        code, _, err = self.run_script("--only", "kozak", environ={run_benchmarks.TOKEN_VARIABLE: "wrong"})
        self.assertEqual(2, code)
        self.assertIn("refused with 401", err)
        self.assertNotIn("wrong", err)

    def test_plain_http_to_another_machine_is_refused_before_anything_is_sent(self):
        code, _, err = self.run_script(environ={run_benchmarks.TOKEN_VARIABLE: TOKEN}, site="http://example.org")
        self.assertEqual(2, code)
        self.assertIn("https", err)
        self.assertEqual([], self.site.headers)

    def test_collect_starts_nothing_and_needs_no_token(self):
        code, out, err = self.run_script("--collect", "tasarsu=11111111-2222-3333-4444-555555555555")
        self.assertEqual(0, code, err)
        self.assertEqual([], self.site.started)
        self.assertIn("| tasarsu | 11111111 | Complete |", out)

    def test_a_failed_run_gets_no_archive_and_a_non_zero_exit(self):
        self.site.stages = ["Failed"]
        code, out, _ = self.run_script("--collect", "kozak=11111111-2222-3333-4444-555555555555")
        self.assertEqual(1, code)
        self.assertIn("| kozak | 11111111 | Failed |", out)
        self.assertFalse(self.out.exists() and any(self.out.iterdir()))


if __name__ == "__main__":
    unittest.main()
