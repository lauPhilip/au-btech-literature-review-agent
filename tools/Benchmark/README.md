# Benchmark comparison

This tool compares a run of TraceableAI with a published systematic review (issue #1018). The reviews are the files of the benchmark set in docs/benchmark. Each one lists the studies the review included, as reference entries. The tool reads a run's archive and says how many of those studies the run also included. For each study the run missed, it says where the run lost it.

```bash
python3 -I tools/Benchmark/compare.py --review docs/benchmark/<file>.json --archive <run.zip> --out report.md
```

The archive is the zip from `/api/workspace/<id>/archive`, which the run page offers as a download. Without `--out` the report goes to standard output. The tool uses the Python standard library only and makes no model calls.

## Running the four benchmark reviews in one go

`run_benchmarks.py` starts the four runs of `docs/benchmark/run-inputs.json` (the start bodies that `run-inputs.md` explains) through the API, waits until each has finished, downloads each archive and compares it as above (issues #1135, #1137).

```bash
TRACEABLEAI_DEV_TOKEN=... python3 -I tools/Benchmark/run_benchmarks.py [--only tasarsu,kozak] [--out benchmark-out]
python3 -I tools/Benchmark/run_benchmarks.py --token-from-network [--only tasarsu,kozak]
python3 -I tools/Benchmark/run_benchmarks.py --collect tasarsu=<run id> kozak=<run id>
```

At most three runs are started together (`--at-once`, the site's `Runs:MaxConcurrentRuns`), and the next starts when one ends. A fourth run started beside three others waits for a slot before its search and again before its evidence; on 8 December that wait was up to 32 minutes of a run's length, which `timeline.py` shows as a gap with no model call (#1331). It needs the developer token, the server's `Quota:AdminToken`, in the environment variable `TRACEABLEAI_DEV_TOKEN`; nothing else is read for it. The token goes in the `X-Dev-Token` header, so the runs use the server's own keys and no key is sent ([wiki page 9](../../docs/wiki/09-api-and-mcp.md#starting-a-review-and-following-it)). The site must be https, so the token never travels in clear text, and the script never prints it. With `--token-from-network` the script sends no token and reads none, for a Claude cloud session whose environment adds the header itself; [wiki page 9](../../docs/wiki/09-api-and-mcp.md#starting-a-review-and-following-it) explains the setup (issue #1219). With `--collect` it starts nothing and needs no token: it waits for runs already started, from the form or an earlier call, and compares them. Each archive and its report land in the output folder, and a table of the runs (stage, included, review studies also included, recall and precision) ends the output. The exit code is 0 when every run completed, 1 when one did not, and 2 when nothing could start.

## Where a run's time went

`timeline.py` prints where a run's time went, from its archive or run folder (issue #1035). It reads `run-timeline.json`, which the run works out in code from its call log, and prints it as two tables: each stage with its first start, wall time, busy time, summed call time, most calls at once, time on the critical path, send-backs and the effort each model was sent; then the critical path, the chain of calls that set the run's length, with the wait before each step. With the archive's ledger it lists the run's steps (search, screening, chaining, full texts and so on) and when each began, from the times the ledger keeps for them (`MemoryReadings`). It ends with the gaps when no model call ran, read from `llm-calls.json`, with the stage before and after each and the steps that ran in it. On the Tasarsu run of 8 December those were the search (2:24) and, of a 41-minute run, 5:46 during citation chaining and the full texts, of which the full texts took 30 seconds.

```bash
python3 -I tools/Benchmark/timeline.py <run.zip or run folder> [--min-gap 30]
```

`--min-gap` is the shortest gap listed, in seconds. A run from before 8 December 2026 has no `run-timeline.json`; the script then says so and exits with 1.

## What it reads

The archive of a systematic run holds the run's ledger, transparent-process.json. The tool reads four parts of it. `RemovedBeforeScreening` lists the records dropped before screening, with the reason: a duplicate, outside the year range, or over the cap per source. `Phases.Screening` lists every screened record with its decision, its group of exclusion reasons and the screener's reasoning. `SelectedSources`, `YearFrom` and `YearTo` say what the run searched. A record found by the search is in one of the first two lists, so a study in neither was never found. The run's id comes from manifest.json.

| Stage in the report | What it means |
|---|---|
| Included | The run included a record that matches the study. |
| Never found by the search | No record of the run matches the study. |
| Found but removed before screening | A matching record was dropped before screening. The reason is given, and for a duplicate, what became of the copy that was kept. |
| Found but not screened | The model call failed for the matching record. |
| Excluded at screening | The screener left the matching record out. Its reason group and its own words are given. |

When several records match one study, the one that went furthest counts.

## How studies are matched

The review files give no separate title, so a run record's title is looked for inside each reference entry. Both are first written the same way: lower case, no accents or punctuation, and American spelling (so "modelling" and "modeling" agree, as do "optimisation" and "optimization"). A record matches when its DOI is in the entry, or its title is, or failing both when a stretch of the entry is at least 90% similar to the title. The last catches typos and broken words in entries taken from a PDF. Titles of fewer than four words or 25 letters do not match on their own, because they are too common to tell studies apart. Such a title of three words or more still counts when it is found whole as most of the entry's title and the entry also holds both the record's year and its first author's surname, as for Bridges et al., "Testing SOAR tools in use" (2023), which has 21 letters (#1305). A title found inside an entry must also be most of the entry's title, since a short generic title is often part of a longer one (#1125). The entry's title is not marked, so the words beside the found title, up to a full stop, comma, semicolon or bracket, stand for the rest of it. At most three such words may be there, or half as many as the title has words. Otherwise the match counts only when the record's year is in the entry, or its first author's surname comes before the title. The same check applies to a match by similarity. So the book chapter "Security Information and Event Management (SIEM)" no longer matches Khayat et al., "Advanced techniques for alert management in security information and event management systems with ensembled deep learning, ...", whose title holds it with ten other words around it. The report lists the matches made by similarity alone, so they can be checked by eye.

## What the numbers mean

Recall is the share of the review's studies that the run included. Precision is the share of the run's included studies that are in the review. Both are measured against the review, not against the truth. The review searched other databases than TraceableAI, and the report names them. A study the run never found may simply not be in TraceableAI's sources. A study the run included and the review did not is not wrong by that fact alone.

## Tests

```bash
python3 -m unittest discover -s tools/Benchmark -v
```

The tests build a small fake archive in the shape a run writes, and `test_run_benchmarks.py` answers the script from a fake site on this machine, so no test reaches the network. CI runs them in the release check job.
