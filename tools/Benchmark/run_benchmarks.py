"""Starts the benchmark runs through the developer API, waits for them, fetches their archives and compares each one
with its published review (issues #1135, #1137).

Usage:
    TRACEABLEAI_DEV_TOKEN=... python3 -I tools/Benchmark/run_benchmarks.py [--only tasarsu,kozak] [--out benchmark-out]
    python3 -I tools/Benchmark/run_benchmarks.py --token-from-network [--only tasarsu,kozak]
    python3 -I tools/Benchmark/run_benchmarks.py --collect tasarsu=<run id> kozak=<run id> [--out benchmark-out]

The inputs are docs/benchmark/run-inputs.json, the start bodies that run-inputs.md explains. The developer token is
read from the environment variable TRACEABLEAI_DEV_TOKEN only, never from an argument or a file, and is sent in the
X-Dev-Token header over HTTPS only (or to a loopback test server); it is never printed. With --token-from-network the
script sends no token and reads none: a cloud session's network adds the header from a secret the script never sees,
so nobody pastes the token into a session (issue #1219). With --collect nothing is
started and no token is needed: the script waits for the given runs and compares them. Each archive and its report
go to the output folder, and a table of the runs ends the output. Standard library only.

At most --at-once runs (default 3, the site's Runs:MaxConcurrentRuns) are started together; the next starts when one
ends. A fourth run started beside three others waits for a slot before its search and again before its evidence, and
on 8 December 2026 that wait made up to 32 minutes of a benchmark run's length (#1331).
"""
import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import archive  # noqa: E402
import comparison  # noqa: E402
import report  # noqa: E402

REPO = Path(__file__).resolve().parents[2]
INPUTS = REPO / "docs" / "benchmark" / "run-inputs.json"
SITE = "https://au-btech-literature-review-agent.dk"
TOKEN_VARIABLE = "TRACEABLEAI_DEV_TOKEN"
FINISHED = {"Complete", "Failed", "Interrupted", "Cancelled"}


class BenchmarkError(Exception):
    pass


def load_inputs(path=INPUTS):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    return [dict(run, body={**data["shared"], **run["body"]}) for run in data["runs"]]


def check_site(site):
    parts = urllib.parse.urlsplit(site)
    if parts.scheme == "https" or (parts.scheme == "http" and parts.hostname in ("127.0.0.1", "localhost", "::1")):
        return site.rstrip("/")
    raise BenchmarkError("The site must be https (or http on this machine), so the token never travels in clear text.")


def request(url, data=None, headers=None, timeout=60):
    req = urllib.request.Request(url, data=data, headers=headers or {}, method="POST" if data is not None else "GET")
    try:
        with urllib.request.urlopen(req, timeout=timeout) as answer:
            return answer.status, answer.read()
    except urllib.error.HTTPError as error:
        return error.code, error.read()


def start(site, token, run):
    body = json.dumps(run["body"]).encode("utf-8")
    headers = {"Content-Type": "application/json"}
    if token is not None:
        headers["X-Dev-Token"] = token
    status, text = request(f"{site}/api/v1/reviews", body, headers)
    if status != 202:
        detail = json.loads(text or b"{}").get("detail", "") if text.startswith(b"{") else ""
        if token is None and status == 401:
            detail = "The network added no valid X-Dev-Token: check the environment's network secret for this site."
        raise BenchmarkError(f"{run['name']}: the start was refused with {status}. {detail}".strip())
    return json.loads(text)["id"]


def wait(site, run_ids, poll_seconds, timeout_seconds, sleep=time.sleep, clock=time.monotonic, refill=None):
    stages, until = {}, clock() + timeout_seconds
    while True:
        for name, run_id in list(run_ids.items()):
            if stages.get(name) in FINISHED:
                continue
            status, text = request(f"{site}/api/v1/reviews/{run_id}")
            if status == 200:
                stages[name] = json.loads(text).get("stage", "")
        if refill is not None:
            refill(stages)
        if all(stages.get(name) in FINISHED for name in run_ids) or clock() >= until:
            return stages
        sleep(poll_seconds)


def fetch_and_compare(site, name, run_id, review_file, out):
    status, data = request(f"{site}/api/workspace/{run_id}/archive", timeout=300)
    if status != 200:
        raise BenchmarkError(f"{name}: the archive of {run_id} answered {status}.")
    zip_path = out / f"{name}-{run_id[:8]}.zip"
    zip_path.write_bytes(data)
    review = json.loads((INPUTS.parent / review_file).read_text(encoding="utf-8"))
    result = comparison.Comparison(review, archive.read(str(zip_path)))
    (out / f"{name}-{run_id[:8]}.md").write_text(report.write(result), encoding="utf-8")
    return result


def table(rows):
    lines = ["| Run | Id | Stage | Included | Review studies also included | Recall | Precision |", "|---|---|---|---|---|---|---|"]
    for name, run_id, stage, result in rows:
        if result is None:
            lines.append(f"| {name} | {run_id[:8]} | {stage} | | | | |")
            continue
        lines.append(f"| {name} | {run_id[:8]} | {stage} | {len(result.run.included)} | {len(result.found)} of "
                     f"{len(result.outcomes)} | {report.percent(result.recall)} | {report.percent(result.precision)} |")
    return "\n".join(lines) + "\n"


def main(argv=None, environ=None, sleep=time.sleep):
    environ = os.environ if environ is None else environ
    parser = argparse.ArgumentParser(description="Start, wait for and compare the benchmark runs.")
    parser.add_argument("--site", default=SITE)
    parser.add_argument("--only", help="comma-separated run names, such as tasarsu,kozak")
    parser.add_argument("--collect", nargs="+", metavar="NAME=ID", help="compare runs already started; starts nothing")
    parser.add_argument("--token-from-network", action="store_true",
                        help="send no token; the session's network adds X-Dev-Token from a secret")
    parser.add_argument("--out", default="benchmark-out")
    parser.add_argument("--poll", type=int, default=60, help="seconds between two looks at the runs")
    parser.add_argument("--timeout", type=int, default=4 * 3600, help="seconds to wait for every run")
    parser.add_argument("--at-once", type=int, default=3, help="most runs started together (default 3)")
    args = parser.parse_args(argv)
    try:
        site = check_site(args.site)
        runs = {run["name"]: run for run in load_inputs()}
        if args.collect:
            run_ids = dict(pair.split("=", 1) for pair in args.collect)
            unknown = sorted(set(run_ids) - set(runs))
            if unknown:
                raise BenchmarkError(f"Unknown run names: {', '.join(unknown)}.")
        else:
            token = None if args.token_from_network else environ.get(TOKEN_VARIABLE, "").strip()
            if token == "":
                raise BenchmarkError(f"Set {TOKEN_VARIABLE} to the developer token; it is read from there only.")
            wanted = [n.strip() for n in args.only.split(",")] if args.only else list(runs)
            unknown = [name for name in wanted if name not in runs]
            if unknown:
                raise BenchmarkError(f"Unknown run name: {unknown[0]}.")
            run_ids, queue = {}, list(wanted)

            def refill(stages):
                while queue and sum(stages.get(n) not in FINISHED for n in run_ids) < max(1, args.at_once):
                    name = queue.pop(0)
                    run_ids[name] = start(site, token, runs[name])
                    print(f"Started {name}: {run_ids[name]}", flush=True)
            refill({})
        stages = wait(site, run_ids, args.poll, args.timeout, sleep=sleep, refill=None if args.collect else refill)
        out = Path(args.out)
        out.mkdir(parents=True, exist_ok=True)
        rows = []
        for name, run_id in run_ids.items():
            stage = stages.get(name, "unknown")
            result = fetch_and_compare(site, name, run_id, runs[name]["review"], out) if stage == "Complete" else None
            rows.append((name, run_id, stage, result))
        sys.stdout.write(table(rows))
        return 0 if all(stage == "Complete" for _, _, stage, _ in rows) else 1
    except BenchmarkError as error:
        sys.stderr.write(f"{error}\n")
        return 2


if __name__ == "__main__":
    sys.exit(main())
