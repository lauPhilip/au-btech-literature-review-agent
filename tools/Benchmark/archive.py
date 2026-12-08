"""Reads what a benchmark comparison needs from the archive of a systematic run (/api/workspace/<id>/archive).

The archive holds the run's ledger, transparent-process.json (ReviewState, written by System.Text.Json with its
default PascalCase names). Every record the search found is in it once or more: in RemovedBeforeScreening when it
was dropped before screening (RemovedRecord: a duplicate, outside the year range or over the per-source cap), and
in Phases.Screening when it was screened (ScreeningLog: Decision "Included", "Excluded" or "Error"). A record the
ledger does not hold was never found by the run's search. A record with Decision "Error" is in Phases.Screening but
was not screened, so the report counts it apart (not_screened), as the flow diagram does (#1144).
"""
import json
import zipfile

LEDGER = "transparent-process.json"
MANIFEST = "manifest.json"
MAX_LEDGER_BYTES = 200 * 1024 * 1024

# The labels of Screening/ExclusionReasons.cs, for the report.
EXCLUSION_LABELS = {
    "off-topic": "Off topic",
    "inclusion-not-met": "Inclusion criteria not met",
    "exclusion-matched": "Matches an exclusion criterion",
    "too-little-information": "Too little information to include",
    "not-peer-reviewed": "Not peer reviewed",
    "reviewer-decision": "Excluded by the reviewer",
    "retracted": "Retracted",
}


class Record:
    """One record of the run: where it ended (stage), and why."""

    REMOVED = "removed"
    SCREENED = "screened"

    def __init__(self, paper_id, title, doi, year, stage, decision, reason, detail="", origin="", authors=None):
        self.paper_id = paper_id or ""
        self.title = title or ""
        self.doi = doi or ""
        self.year = year or 0
        self.stage = stage
        self.decision = decision
        self.reason = reason or ""
        self.detail = detail or ""
        self.origin = origin or ""
        self.authors = [a for a in authors or [] if isinstance(a, str) and a.strip()]

    @property
    def included(self):
        return self.stage == Record.SCREENED and self.decision.lower() == "included"


class Run:
    def __init__(self, run_id, ledger):
        self.run_id = run_id
        self.ledger = ledger
        self.query = ledger.get("SearchQuery") or ""
        unavailable = set(ledger.get("UnavailableSources") or [])
        self.sources = [s for s in (ledger.get("SelectedSources") or []) if s not in unavailable]
        self.year_from = ledger.get("YearFrom") or 0
        self.year_to = ledger.get("YearTo") or 0
        stats = ledger.get("Stats") or {}
        self.identified = stats.get("TotalIdentified") or 0
        settings = ledger.get("RunSettings") or {}
        self.model = settings.get("Model") or "" if isinstance(settings, dict) else ""
        self.records = [_removed(r) for r in ledger.get("RemovedBeforeScreening") or [] if isinstance(r, dict)]
        screening = (ledger.get("Phases") or {}).get("Screening") or []
        self.records += [_screened(s) for s in screening if isinstance(s, dict)]

    @property
    def included(self):
        return [r for r in self.records if r.included]

    @property
    def screened(self):
        return [r for r in self.records if r.stage == Record.SCREENED]

    @property
    def not_screened(self):
        return [r for r in self.screened if r.decision.lower() == "error"]

    @property
    def removed(self):
        return [r for r in self.records if r.stage == Record.REMOVED]


def _removed(r):
    reason = r.get("Reason") or ""
    detail = f"duplicate of {r['DuplicateOf']}" if r.get("DuplicateOf") else ""
    return Record(r.get("PaperId"), r.get("Title"), r.get("Doi"), r.get("Year"), Record.REMOVED, "", reason,
                  detail, r.get("Source") or "")


def _screened(s):
    decision = s.get("Decision") or ""
    reason = ""
    if decision.lower() == "excluded":
        key = s.get("ExclusionReason")
        reason = EXCLUSION_LABELS.get(key, "Reason not recorded")
    elif decision.lower() == "error":
        reason = "Not screened: the model call failed"
    return Record(s.get("PaperId"), s.get("Title"), s.get("Doi"), s.get("Year"), Record.SCREENED, decision, reason,
                  s.get("Reasoning") or "", s.get("Origin") or "", s.get("Authors"))


def _entry(zf, name):
    """The archive entry with this name: at the root, or failing that in any folder."""
    names = zf.namelist()
    if name in names:
        return name
    nested = [n for n in names if n.rsplit("/", 1)[-1] == name and not n.startswith("SourcePapers/")]
    return nested[0] if nested else None


def read(path):
    with zipfile.ZipFile(path) as zf:
        name = _entry(zf, LEDGER)
        if name is None:
            raise ValueError(f"{path} has no {LEDGER}; is it the archive of a systematic run?")
        if zf.getinfo(name).file_size > MAX_LEDGER_BYTES:
            raise ValueError(f"{name} is larger than {MAX_LEDGER_BYTES} bytes")
        ledger = json.loads(zf.read(name).decode("utf-8-sig"))
        run_id = ledger.get("ReviewId") or ""
        manifest = _entry(zf, MANIFEST)
        if manifest is not None and zf.getinfo(manifest).file_size < MAX_LEDGER_BYTES:
            try:
                run_id = json.loads(zf.read(manifest).decode("utf-8-sig")).get("RunId") or run_id
            except (ValueError, AttributeError):
                pass
    if not isinstance(ledger, dict):
        raise ValueError(f"{LEDGER} is not a JSON object")
    return Run(run_id, ledger)
