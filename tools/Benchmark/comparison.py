"""The comparison of a run with a published review: what became of each of the review's included studies."""
import archive
import match

NEVER_FOUND = "never found by the search"
REMOVED = "found but removed before screening"
EXCLUDED = "excluded at screening"
NOT_SCREENED = "found but not screened"
INCLUDED = "included"

# When several records of the run match one study, the one that went furthest decides its stage.
_RANK = {INCLUDED: 0, EXCLUDED: 1, NOT_SCREENED: 2, REMOVED: 3}


class Outcome:
    """What became of one of the review's included studies in the run."""

    def __init__(self, study):
        self.study = study
        self.stage = NEVER_FOUND
        self.record = None
        self.how = ""
        self.score = 0.0


def _stage(record):
    if record.stage == archive.Record.REMOVED:
        return REMOVED
    if record.included:
        return INCLUDED
    if record.decision.lower() == "excluded":
        return EXCLUDED
    return NOT_SCREENED


class Comparison:
    def __init__(self, review, run):
        self.review = review
        self.run = run
        self.outcomes = [Outcome(s) for s in review.get("included") or [] if isinstance(s, dict)]
        refs = [match.Reference(s.get("reference") or "") for s in (o.study for o in self.outcomes)]
        self.matched_records = set()
        for record in run.records:
            for outcome, ref in zip(self.outcomes, refs):
                found = match.match(record.title, record.doi, ref, record.year, record.authors)
                if found is None:
                    continue
                if record.included:
                    self.matched_records.add(id(record))
                stage = _stage(record)
                better = outcome.record is None or _RANK[stage] < _RANK[outcome.stage] or (
                    _RANK[stage] == _RANK[outcome.stage] and found[1] > outcome.score)
                if better:
                    outcome.stage, outcome.record, outcome.how, outcome.score = stage, record, found[0], found[1]

    @property
    def found(self):
        return [o for o in self.outcomes if o.stage == INCLUDED]

    @property
    def missed(self):
        return [o for o in self.outcomes if o.stage != INCLUDED]

    @property
    def run_only(self):
        return [r for r in self.run.included if id(r) not in self.matched_records]

    @property
    def recall(self):
        return len(self.found) / len(self.outcomes) if self.outcomes else None

    @property
    def precision(self):
        included = self.run.included
        return (len(included) - len(self.run_only)) / len(included) if included else None
