"""Prints where a run's time went, from its archive (/api/workspace/<id>/archive) or run folder (#1035).

The run writes its timeline in code (RunTimeline.cs, run-timeline.json): per stage the first start, the last end, the
wall time, the busy time, the summed call time, the most calls at once, the time on the critical path, the send-backs
and the efforts each model was sent. This script reads that file and prints it as tables, so runs can be compared
before and after a change. It adds the gaps when no model call ran (search, full-text downloads, enrichment), read
from llm-calls.json, with the stage before and after each gap and the steps of the run that ran in it, read from the
times the ledger (transparent-process.json, MemoryReadings) holds for each step. It calls no model and changes no file.

Usage: python3 -I tools/Benchmark/timeline.py <archive.zip | run folder> [--min-gap SECONDS]
"""
import argparse
import json
import re
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

TIMELINE = "run-timeline.json"
CALLS = "llm-calls.json"
LEDGER = "transparent-process.json"
MAX_BYTES = 200 * 1024 * 1024


def read_files(path):
    """Returns (timeline, calls, steps) from an archive or a run folder; each is None when its file is missing."""
    path = Path(path)
    texts = {}
    if path.is_dir():
        for name in (TIMELINE, CALLS, LEDGER):
            if (path / name).is_file() and (path / name).stat().st_size <= MAX_BYTES:
                texts[name] = (path / name).read_text(encoding="utf-8")
    else:
        with zipfile.ZipFile(path) as z:
            for info in z.infolist():
                name = info.filename.rsplit("/", 1)[-1]
                if name in (TIMELINE, CALLS, LEDGER) and name not in texts and info.file_size <= MAX_BYTES:
                    texts[name] = z.read(info).decode("utf-8")
    timeline = json.loads(texts[TIMELINE]) if TIMELINE in texts else None
    calls = None
    if CALLS in texts:
        log = json.loads(texts[CALLS])
        calls = log.get("Calls") if isinstance(log, dict) else log
    steps = None
    if LEDGER in texts:
        readings = json.loads(texts[LEDGER]).get("MemoryReadings") or []
        steps = [(r.get("Step") or "", parse(r.get("Utc"))) for r in readings if parse(r.get("Utc"))]
    return timeline, calls, steps


def step_spans(steps, first, last):
    """The run's steps as (step, offset ms, length ms) from the first call, a repeated step merged into one."""
    merged = []
    for step, at in sorted(steps or [], key=lambda s: s[1]):
        if not merged or merged[-1][0] != step:
            merged.append((step, at))
    ends = [at for _, at in merged[1:]] + [last]
    return [(step, ms_between(first, at), ms_between(at, max(end, at))) for (step, at), end in zip(merged, ends)]


def during(offset, length, spans):
    """The steps that ran for at least a second during a stretch of the run, by their offsets."""
    return ", ".join(step for step, at, ms in spans if min(at + ms, offset + length) - max(at, offset) >= 1000) or "?"


def parse(text):
    """Reads an instant as llm-calls.json writes it ("2026-12-08 13:50:41.328 UTC") or as ISO 8601."""
    if not isinstance(text, str) or not text.strip():
        return None
    try:
        text = text.strip().removesuffix(" UTC").replace("Z", "+00:00")
        text = re.sub(r"(\.\d{6})\d+", r"\1", text)
        t = datetime.fromisoformat(text)
    except ValueError:
        return None
    return t if t.tzinfo else t.replace(tzinfo=timezone.utc)


def gaps(calls, min_ms=30000):
    """The stretches when no model call ran, at least min_ms long: (offset ms, length ms, stage before, stage after)."""
    spans = []
    for c in calls or []:
        start, end = parse(c.get("StartedUtc")), parse(c.get("EndedUtc"))
        if start and end and end >= start:
            spans.append((start, end, c.get("Stage") or "unlabelled"))
    spans.sort(key=lambda s: (s[0], s[1]))
    if not spans:
        return []
    first = spans[0][0]
    found = []
    reach, before = spans[0][1], spans[0][2]
    for start, end, stage in spans[1:]:
        if start > reach:
            ms = ms_between(reach, start)
            if ms >= min_ms:
                found.append((ms_between(first, reach), ms, before, stage))
        if end >= reach:
            reach, before = end, stage
    return found


def ms_between(a, b):
    return round((b - a).total_seconds() * 1000)


def clock(ms):
    seconds = round((ms or 0) / 1000)
    return f"{seconds // 60}:{seconds % 60:02d}"


def table(header, rows):
    widths = [max(len(str(r[i])) for r in [header] + rows) for i in range(len(header))]
    text = [any(any(ch.isalpha() for ch in str(r[i])) for r in rows) for i in range(len(header))]

    def line(r):
        return "  ".join(str(v).ljust(w) if t else str(v).rjust(w) for v, w, t in zip(r, widths, text)).rstrip()
    return [line(header), line(["-" * w for w in widths])] + [line(r) for r in rows]


def render(timeline, found, steps=None):
    t = timeline
    first, last = parse(t.get("StartedUtc")), parse(t.get("EndedUtc"))
    spans = step_spans(steps, first, last) if steps and first and last else []
    out = [f"Run: {t.get('Calls', 0)} model calls from {t.get('StartedUtc')} to {t.get('EndedUtc')}.",
           f"Span {clock(t.get('SpanMs'))}, a model call running {clock(t.get('ModelBusyMs'))}, "
           f"none running {clock(t.get('NoModelMs'))}, at most {t.get('MostAtOnce', 0)} calls at once. "
           f"Critical path {clock(t.get('CriticalPathMs'))} (min:s).", "", "Stages, in order of their first call:"]
    rows = [[s.get("Stage", ""), s.get("Calls", 0), clock(s.get("OffsetMs")), clock(s.get("WallMs")),
             clock(s.get("BusyMs")), clock(s.get("CallMs")), s.get("MostAtOnce", 0),
             clock(s.get("CriticalMs")) if s.get("CriticalMs") else "", s.get("SendBacks") or "",
             "; ".join(s.get("Efforts") or [])] for s in t.get("Stages") or []]
    out += table(["Stage", "Calls", "Starts", "Wall", "Busy", "Call time", "At once", "Critical", "Sent back",
                  "Model: effort"], rows)
    out += ["", "Critical path, the chain of calls that set the run's length:"]
    steps = [[s.get("Stage", ""), s.get("Calls", 0), clock(s.get("CallMs")), clock(s.get("WaitMs"))]
             for s in t.get("CriticalPath") or []]
    out += table(["Stage", "Calls", "Call time", "Wait before"], steps)
    out += [""]
    if spans:
        out.append("Steps of the run, from the ledger, timed from the first model call:")
        out += table(["Step", "Starts", "Length"], [[step, clock(at) if at > -500 else "-" + clock(-at), clock(ms)]
                                                   for step, at, ms in spans])
        out += [""]
    if found is None:
        out.append("The archive has no llm-calls.json, so the gaps are not shown.")
    elif not found:
        out.append("No gap without a model call reaches the threshold.")
    else:
        out.append("Gaps when no model call ran:")
        header = ["Starts", "Length", "After", "Before"] + (["During"] if spans else [])
        out += table(header, [[clock(at), clock(ms), a, b] + ([during(at, ms, spans)] if spans else [])
                              for at, ms, a, b in found])
    return "\n".join(out)


def main(argv=None):
    parser = argparse.ArgumentParser(description="Print where a run's time went, from its archive or run folder.")
    parser.add_argument("path", help="the run archive (.zip) or run folder")
    parser.add_argument("--min-gap", type=float, default=30, help="shortest gap to list, in seconds (default 30)")
    args = parser.parse_args(argv)
    timeline, calls, steps = read_files(args.path)
    if timeline is None:
        print(f"{args.path} has no {TIMELINE}; runs write it from 8 December 2026 on.", file=sys.stderr)
        return 1
    found = None if calls is None else gaps(calls, round(args.min_gap * 1000))
    print(render(timeline, found, steps))
    return 0


if __name__ == "__main__":
    sys.exit(main())
