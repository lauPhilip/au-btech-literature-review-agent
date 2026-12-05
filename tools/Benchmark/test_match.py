"""Tests of match.py: how a run record's title is found in a review's reference entry."""
import unittest

import match

FAWZI = ("A. Fawzi, M. Balog, A. Huang, Discovering faster matrix multiplication algorithms with reinforcement "
         "learning, Nature 610 (2022) 47–53, https://doi.org/10.1038/s41586-022-05172-4")
GAO = ("Gao H, Xue J. Modelling and economic assessment of electric transformation of agricultural tractors "
       "fuelled with diesel. Sustain Energy Technol Assess 2020;39: 100697.")
LOMBARDI = ("Lombardi GV, Berni R. Renewable energy in agriculture: farmers willingness-topay for a photovoltaic "
            "electric farm tractor. J Clean Prod 2021;313:127520.")
CHI = ("M. Chi, W. Pang, A generalized neural solver based on LLM-guided heuristic evoluation framework for "
       "solving diverse variants of vehicle routing problems, Expert Syst. Appl. 296 (2026) 128876")


class NormaliseTests(unittest.TestCase):
    def test_case_punctuation_and_diacritics(self):
        self.assertEqual(match.normalise("Lagnelöv’s Søren: Cost-Analysis!"), "lagnelov s soren cost analysis")

    def test_british_and_american_spelling_agree(self):
        pairs = [("Modelling optimisation", "Modeling optimization"), ("analysed behaviour", "analyzed behavior"),
                 ("labelled centre", "labeled center"), ("organisations", "organizations"),
                 ("paediatric programme", "pediatric program")]
        for british, american in pairs:
            with self.subTest(british=british):
                self.assertEqual(match.normalise(british), match.normalise(american))


class MatchTests(unittest.TestCase):
    def test_exact_title_inside_the_reference(self):
        ref = match.Reference(FAWZI)
        title = "Discovering faster matrix multiplication algorithms with reinforcement learning"
        self.assertEqual(match.match(title, None, ref), ("title", 1.0))

    def test_spelling_variant(self):
        title = "Modeling and Economic Assessment of Electric Transformation of Agricultural Tractors Fueled with Diesel"
        self.assertEqual(match.match(title, None, match.Reference(GAO)), ("title", 1.0))

    def test_line_break_hyphen_in_the_reference(self):
        title = "Renewable energy in agriculture: Farmers' willingness-to-pay for a photovoltaic electric farm tractor"
        how = match.match(title, None, match.Reference(LOMBARDI))
        self.assertIsNotNone(how)

    def test_typo_in_the_reference_matches_by_similarity(self):
        title = ("A generalized neural solver based on LLM-guided heuristic evolution framework for solving "
                 "diverse variants of vehicle routing problems")
        how, score = match.match(title, None, match.Reference(CHI))
        self.assertEqual(how, "fuzzy")
        self.assertGreaterEqual(score, match.FUZZY_THRESHOLD)

    def test_doi_inside_the_reference(self):
        ref = match.Reference(FAWZI)
        self.assertEqual(match.match("Another title", "10.1038/S41586-022-05172-4", ref), ("doi", 1.0))
        self.assertIsNone(match.match("Another title", "10.1038/s41586-022-05172", ref))

    def test_short_title_never_matches(self):
        for title in ("Reinforcement learning", "Nature", "Electric farm tractor"):
            with self.subTest(title=title):
                self.assertIsNone(match.match(title, None, match.Reference(LOMBARDI + " " + FAWZI)))

    def test_different_study_does_not_match(self):
        title = "Discovering state-of-the-art reinforcement learning algorithms"
        self.assertIsNone(match.match(title, None, match.Reference(FAWZI)))


if __name__ == "__main__":
    unittest.main()
