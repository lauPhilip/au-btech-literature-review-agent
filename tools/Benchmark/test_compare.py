"""Tests of compare.py on a small fake archive in the shape a systematic run writes (RunArchive, ReviewState)."""
import io
import json
import tempfile
import unittest
import zipfile
from contextlib import redirect_stdout
from pathlib import Path

import archive
import compare
import comparison

REVIEW = {
    "review": {"authors": "Doe, J., & Roe, R.", "title": "Electric tractors: a review", "journal": "Test Journal",
               "year": 2026},
    "search": {"sources": ["Scopus", "Web of Science"], "years": "2018-2025"},
    "included": [
        {"id": "[1]", "ref": 1, "reference": "Ali D, Wei P. Unlocking the potential of electric and hybrid tractors "
                                             "via sensitivity and techno-economic analysis. Appl Energy 2025;377:124545."},
        {"id": "[2]", "ref": 2, "reference": "Gao H, Xue J. Modelling and economic assessment of electric "
                                             "transformation of agricultural tractors fuelled with diesel. 2020."},
        {"id": "[3]", "ref": 3, "reference": "Proctor KW. Total cost of ownership of a compact battery electric "
                                             "agricultural tractor [Report]. Oregon State University; 2022."},
        {"id": "[4]", "ref": 4, "reference": "Sok J, Hoestra J. Will farmers go electric? How Dutch environmental "
                                             "regulation affects tractor purchase motivations. 2023."},
        {"id": "[5]", "ref": 5, "reference": "Bessette DL. Battery electric tractors: small-scale organic growers' "
                                             "preferences, perceptions, and concerns. Energies 2022."},
    ],
}


def screened(paper_id, title, decision, reason=None, reasoning=""):
    return {"PaperId": paper_id, "Title": title, "Decision": decision, "Reasoning": reasoning, "ApaCitation": "",
            "BriefSummary": "", "VenueType": "Journals", "VenueName": "", "Year": 2022, "Authors": [], "Doi": None,
            "Url": None, "Abstract": None, "ModelDecision": None, "HumanReviewed": False, "Origin": "database search",
            "ExclusionReason": reason}


LEDGER = {
    "ReviewId": "ledger-id", "SearchQuery": "electric tractors", "Stats": {"TotalIdentified": 7},
    "SelectedSources": ["OpenAlex", "arXiv", "CORE"], "UnavailableSources": ["CORE"], "YearFrom": 2018,
    "YearTo": 2025, "RunSettings": {"Model": "fake-model"},
    "RemovedBeforeScreening": [
        {"PaperId": "W4", "Title": "Will farmers go electric? How Dutch environmental regulation affects tractor "
                                   "purchase motivations", "Source": "OpenAlex", "QueryUsed": "q", "Year": 2023,
         "Reason": "Duplicate", "DuplicateOf": "W9", "Doi": None},
    ],
    "Phases": {"Screening": [
        screened("W1", "Unlocking the Potential of Electric and Hybrid Tractors via Sensitivity and Techno-Economic "
                       "Analysis", "Included"),
        screened("W2", "Modeling and economic assessment of electric transformation of agricultural tractors fueled "
                       "with diesel", "Included"),
        screened("W5", "Battery electric tractors: small-scale organic growers' preferences, perceptions, and "
                       "concerns", "Excluded", "off-topic", "About growers' views, | not economics."),
        screened("W9", "Will farmers go electric? Dutch regulation and tractor purchase", "Excluded",
                 "inclusion-not-met", "No economic analysis."),
        screened("W7", "Electric tractors", "Included"),
        screened("W8", "Autonomous electric tractors for vineyards: a field trial", "Excluded", "off-topic"),
        screened("W10", "Hydrogen fuel cells for forestry harvesters", "Error"),
    ]},
}


def write_archive(folder, ledger=LEDGER):
    path = Path(folder) / "run.zip"
    with zipfile.ZipFile(path, "w") as zf:
        zf.writestr("main.tex", "\\documentclass{article}")
        zf.writestr("run.json", "{}")
        zf.writestr("transparent-process.json", json.dumps(ledger, indent=2))
        zf.writestr("prisma-report.json", "{}")
        zf.writestr("SourcePapers/W1.pdf", b"%PDF")
        zf.writestr("manifest.json", json.dumps({"RunId": "run-42", "Files": []}))
    return path


class CompareTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        cls.the_run = archive.read(write_archive(cls.tmp.name))
        cls.result = comparison.Comparison(REVIEW, cls.the_run)
        cls.by_id = {o.study["id"]: o for o in cls.result.outcomes}

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def test_reads_the_ledger_and_manifest(self):
        self.assertEqual(self.the_run.run_id, "run-42")
        self.assertEqual(self.the_run.sources, ["OpenAlex", "arXiv"])
        self.assertEqual(len(self.the_run.removed), 1)
        self.assertEqual(len(self.the_run.screened), 7)
        self.assertEqual([r.paper_id for r in self.the_run.not_screened], ["W10"])
        self.assertEqual(len(self.the_run.included), 3)

    def test_exact_match_is_included(self):
        self.assertEqual(self.by_id["[1]"].stage, comparison.INCLUDED)
        self.assertEqual(self.by_id["[1]"].how, "title")

    def test_spelling_variant_is_included(self):
        self.assertEqual(self.by_id["[2]"].stage, comparison.INCLUDED)

    def test_study_the_search_never_found(self):
        self.assertEqual(self.by_id["[3]"].stage, comparison.NEVER_FOUND)
        self.assertIsNone(self.by_id["[3]"].record)

    def test_study_removed_as_a_duplicate(self):
        outcome = self.by_id["[4]"]
        self.assertEqual(outcome.stage, comparison.REMOVED)
        self.assertEqual(outcome.record.reason, "Duplicate")

    def test_study_excluded_at_screening(self):
        outcome = self.by_id["[5]"]
        self.assertEqual(outcome.stage, comparison.EXCLUDED)
        self.assertEqual(outcome.record.reason, "Off topic")

    def test_run_only_study_and_short_title(self):
        # "Electric tractors" is in several references but too short to match, so it counts as the run's own.
        self.assertEqual([r.paper_id for r in self.result.run_only], ["W7"])
        self.assertAlmostEqual(self.result.recall, 2 / 5)
        self.assertAlmostEqual(self.result.precision, 2 / 3)

    def test_report_names_each_stage_and_the_review_sources(self):
        out = Path(self.tmp.name) / "report.md"
        args = ["--review", str(Path(self.tmp.name) / "review.json"), "--archive",
                str(Path(self.tmp.name) / "run.zip"), "--out", str(out)]
        Path(args[1]).write_text(json.dumps(REVIEW), encoding="utf-8")
        self.assertEqual(compare.main(args), 0)
        text = out.read_text(encoding="utf-8")
        self.assertIn("# How run run-42 compares with Doe, J., & Roe, R. (2026)", text)
        self.assertIn("The review searched Scopus and Web of Science", text)
        self.assertIn("The run searched OpenAlex and arXiv, for 2018 to 2025", text)
        self.assertIn("| Recall against the review | 40% |", text)
        self.assertIn("| Precision against the review | 67% |", text)
        self.assertIn("| Records the run screened | 6 |", text)
        self.assertIn("| Records the model could not screen | 1 |", text)
        self.assertIn("| [3] | Proctor KW.", text)
        self.assertIn("never found by the search", text)
        self.assertIn("Duplicate; the copy kept", text)
        self.assertIn("was excluded", text)
        self.assertIn("Off topic. The screener wrote: \"About growers' views, \\| not economics.\"", text)
        self.assertIn("| Electric tractors | 2022 | database search |", text)

    def test_report_goes_to_standard_output_without_out(self):
        review = Path(self.tmp.name) / "review.json"
        review.write_text(json.dumps(REVIEW), encoding="utf-8")
        buffer = io.StringIO()
        with redirect_stdout(buffer):
            compare.main(["--review", str(review), "--archive", str(Path(self.tmp.name) / "run.zip")])
        self.assertIn("## Summary", buffer.getvalue())

    def test_archive_without_a_ledger_is_refused(self):
        path = Path(self.tmp.name) / "empty.zip"
        with zipfile.ZipFile(path, "w") as zf:
            zf.writestr("manifest.json", "{}")
        with self.assertRaises(ValueError):
            archive.read(path)


if __name__ == "__main__":
    unittest.main()
