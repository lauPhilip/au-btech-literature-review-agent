"""Compares a TraceableAI run with a published systematic review of the benchmark set (issue #1018).

Usage:
    python3 -I tools/Benchmark/compare.py --review docs/benchmark/<file>.json --archive <run.zip> [--out report.md]

The review file is one of docs/benchmark/*.json. The archive is the zip from /api/workspace/<id>/archive. The
report says, in Markdown, how many of the review's included studies the run also included, and for each one it
missed, the stage that lost it. Standard library only.
"""
import argparse
import json
import sys
from pathlib import Path

# Run with -I, Python leaves the script's own folder off the path, so the modules beside it are added here.
sys.path.insert(0, str(Path(__file__).resolve().parent))

import archive  # noqa: E402
import comparison  # noqa: E402
import report  # noqa: E402


def main(argv=None):
    parser = argparse.ArgumentParser(description="Compare a TraceableAI run with a published systematic review.")
    parser.add_argument("--review", required=True, help="a review of the benchmark set, docs/benchmark/<file>.json")
    parser.add_argument("--archive", required=True, help="the run's archive, the zip from /api/workspace/<id>/archive")
    parser.add_argument("--out", help="write the Markdown report here instead of to standard output")
    args = parser.parse_args(argv)
    with open(args.review, encoding="utf-8") as f:
        review = json.load(f)
    result = comparison.Comparison(review, archive.read(args.archive))
    text = report.write(result)
    if args.out:
        Path(args.out).write_text(text, encoding="utf-8")
    else:
        sys.stdout.write(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
