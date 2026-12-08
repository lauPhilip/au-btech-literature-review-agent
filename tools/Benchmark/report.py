"""Writes the Markdown report of a benchmark comparison (compare.Comparison)."""
import archive
import comparison as compare
import match

MAX_CELL = 300


def cell(text, limit=MAX_CELL):
    """Text from papers and the ledger is data: one line, no table breaks, no HTML, cut to a readable length."""
    text = cut(text, limit).replace("\\", "\\\\").replace("|", "\\|")
    return text.replace("<", "&lt;").replace(">", "&gt;").replace("`", "'")


def cut(text, limit):
    text = " ".join(str(text or "").split())
    return text if len(text) <= limit else text[:limit - 1].rstrip() + "…"


def percent(value):
    return "n/a" if value is None else f"{value * 100:.0f}%"


def _and(items):
    items = [str(i) for i in items if i]
    if not items:
        return "no sources on record"
    return items[0] if len(items) == 1 else ", ".join(items[:-1]) + " and " + items[-1]


def _years(start, end):
    if start and end:
        return f"{start} to {end}"
    return f"from {start}" if start else (f"up to {end}" if end else "any year")


def _detail(outcome, by_id):
    record = outcome.record
    if record is None:
        return "No record of the run has this title or DOI."
    if outcome.stage == compare.REMOVED:
        text = record.reason or "Reason not recorded"
        kept = by_id.get(record.detail.removeprefix("duplicate of ")) if record.detail else None
        if kept is not None:
            fate = kept.decision.lower() or "kept"
            text += f"; the copy kept (\"{cut(kept.title, 120)}\") was {fate}"
        return text
    if outcome.stage == compare.EXCLUDED:
        return f"{record.reason}. The screener wrote: \"{cut(record.detail, 240)}\""
    return record.reason or record.decision or ""


def _opening(c):
    r = c.review.get("review") or {}
    run = c.run
    lines = [
        f"# How run {run.run_id or '(unknown)'} compares with {r.get('authors', 'the review')} ({r.get('year', '')})",
        "",
        f"This report compares a run of TraceableAI with the published systematic review \"{cell(r.get('title'))}\" "
        f"by {cell(r.get('authors'))}, in {cell(r.get('journal'))} ({r.get('year', '')}). The review included "
        f"{len(c.outcomes)} studies and the run included {len(run.included)}. Of the review's studies, the run "
        f"included {len(c.found)}, so its recall is {percent(c.recall)}. The rest of this report shows where the "
        "run lost each of the others, and which studies the run included that the review did not.",
        "",
    ]
    search = c.review.get("search") or {}
    lines += [
        f"The review searched {_and(search.get('sources') or [])}, for {cell(search.get('years') or 'the years it states')}. "
        f"The run searched {_and(run.sources)}, for {_years(run.year_from, run.year_to)}. The two did not search "
        "the same databases, so a study the run never found may simply not be in TraceableAI's sources. Precision "
        "here is measured against the review: a study the run included and the review did not is not wrong by "
        "that fact alone.",
        "",
    ]
    return lines


def _summary(c):
    run = c.run
    return [
        "## Summary", "",
        "| Measure | Value |", "|---|---|",
        f"| Studies the review included | {len(c.outcomes)} |",
        f"| Records the run found | {run.identified or len(run.records)} |",
        f"| Records the run screened | {len(run.screened) - len(run.not_screened)} |",
    ] + ([f"| Records the model could not screen | {len(run.not_screened)} |"] if run.not_screened else []) + [
        f"| Studies the run included | {len(run.included)} |",
        f"| Review studies the run also included | {len(c.found)} |",
        f"| Recall against the review | {percent(c.recall)} |",
        f"| Precision against the review | {percent(c.precision)} |",
        "",
    ]


def _missed(c):
    lines = ["## Where the run lost the review's studies", ""]
    if not c.missed:
        return lines + ["The run included every study the review included.", ""]
    stages = [compare.NEVER_FOUND, compare.REMOVED, compare.NOT_SCREENED, compare.EXCLUDED]
    counts = {s: sum(1 for o in c.missed if o.stage == s) for s in stages}
    lines += [
        f"The run missed {len(c.missed)} of the review's {len(c.outcomes)} studies. The table counts them by the "
        "stage that lost them, and the next table names each one.", "",
        "| Stage | Studies |", "|---|---|",
    ]
    lines += [f"| {s[0].upper() + s[1:]} | {n} |" for s, n in counts.items() if n]
    lines += ["", "| Study | Reference | Stage | Why |", "|---|---|---|---|"]
    by_id = {r.paper_id: r for r in c.run.records if r.stage == archive.Record.SCREENED and r.paper_id}
    for o in c.missed:
        lines.append(f"| {cell(o.study.get('id'), 20)} | {cell(o.study.get('reference'), 200)} | {o.stage} "
                     f"| {cell(_detail(o, by_id), 400)} |")
    return lines + [""]


def _run_only(c):
    lines = ["## Studies the run included that the review did not", ""]
    only = c.run_only
    if not only:
        return lines + ["Every study the run included is also in the review.", ""]
    lines += [f"The run included {len(only)} {'study' if len(only) == 1 else 'studies'} that {'is' if len(only) == 1 else 'are'} not among the review's. Some may fall outside "
              "the review's years or criteria; others may be studies the review did not find.", "",
              "| Title | Year | Found by |", "|---|---|---|"]
    lines += [f"| {cell(r.title, 200)} | {r.year or ''} | {cell(r.origin, 40)} |" for r in only]
    return lines + [""]


def _method(c):
    fuzzy = [o for o in c.outcomes if o.record is not None and o.how == "fuzzy"]
    lines = [
        "## How the studies were matched", "",
        "The review gives each study as a reference entry, not as a separate title. A run record matches a study "
        "when its DOI is in the entry, when its title is in the entry once both are written the same way (lower "
        "case, no accents or punctuation, American spelling), or failing both when a stretch of the entry is at "
        f"least {match_threshold()} similar to the title. Titles shorter than {_min_words()} words are not "
        "matched, because they are too common to tell studies apart.", "",
    ]
    if fuzzy:
        lines += ["These matches were made by similarity alone. Check them by eye.", "",
                  "| Study | Run title | Similarity |", "|---|---|---|"]
        lines += [f"| {cell(o.study.get('id'), 20)} | {cell(o.record.title, 200)} | {o.score:.2f} |" for o in fuzzy]
        lines.append("")
    return lines


def match_threshold():
    return f"{match.FUZZY_THRESHOLD:.0%}"


def _min_words():
    return match.MIN_TITLE_WORDS


def write(c):
    return "\n".join(_opening(c) + _summary(c) + _missed(c) + _run_only(c) + _method(c))
