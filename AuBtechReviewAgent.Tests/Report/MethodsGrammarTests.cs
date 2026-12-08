using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Singular and plural in the methods written in code (issue #677, run 8942b961).</summary>
public class MethodsGrammarTests
{
    [Fact]
    public void One_screening_error_is_singular()
    {
        string one = MethodsSectionWriter.SelectionProcess(false, new ReviewStats { ScreeningErrors = 1 });
        Assert.Contains("The model call failed for 1 record, so it could not be screened; it is listed in the run ledger.", one);
        string two = MethodsSectionWriter.SelectionProcess(false, new ReviewStats { ScreeningErrors = 2 });
        Assert.Contains("The model call failed for 2 records, so they could not be screened; they are listed in the run ledger.", two);
        string single = MethodsSectionWriter.SelectionProcess(false, new ReviewStats { Screened = 1, Included = 1, DualScreened = 1 });
        Assert.Contains("The two screenings agreed on 1 of 1 record;", single);
        Assert.Contains("Of 1 record screened, 1 was included and 0 excluded.", single);
    }

    [Fact]
    public void Reused_screening_decisions_do_not_open_a_sentence_on_a_numeral()
    {
        string text = MethodsSectionWriter.SelectionProcess(false, new ReviewStats { CacheHits = 3 });
        Assert.Contains("From an earlier identical run (same record, criteria, model and prompt version), 3 screening decisions or search responses were reused;", text);
        Assert.Empty(LedgerGen.CountWording(text));
    }

    [Fact]
    public void Every_count_in_the_screening_text_agrees_with_its_noun_and_opens_no_sentence() =>
        FsFuzz.Check(nameof(Every_count_in_the_screening_text_agrees_with_its_noun_and_opens_no_sentence), LedgerGen.Ledgers, l =>
        {
            var s = l.State.Stats;
            string text = string.Join(" ",
                MethodsSectionWriter.SelectionProcess(l.Seed % 2 == 0, s, humanReviewRequested: l.Seed % 3 == 0),
                ExclusionReasons.Sentence(l.State.Phases.Screening) ?? "",
                CitationMarkers.MarkedSentence(s.UncertainDecisions),
                ThematicSynthesis.CoverageSentence(s.FullTextRetrieved, s.Included, Array.Empty<UncodedStudy>()));
            var problems = LedgerGen.CountWording(text);
            Assert.True(problems.Count == 0, $"{string.Join("; ", problems)} in: {text}");
        }, 500, l => l.ToString());

    [Fact]
    public void Two_sources_are_both_sources()
    {
        string text = MethodsSectionWriter.SearchStrategy("q1", new[] { "q1", "q2" }, 10, 0, 0,
            yields: new[] { new SearchStringYield("q1", 2, 20, 20), new SearchStringYield("q2", 2, 20, 5) });
        Assert.Contains("The additional search string was run against both sources.", text);
        string three = MethodsSectionWriter.SearchStrategy("q1", new[] { "q1", "q2" }, 10, 0, 0,
            yields: new[] { new SearchStringYield("q1", 3, 30, 30), new SearchStringYield("q2", 3, 30, 5) });
        Assert.Contains("run against all 3 sources", three);
    }

    [Fact]
    public void Two_references_skipped_for_coming_from_arXiv_say_they_came()
    {
        var audit = new ReferenceEnrichmentFile();
        audit.References.Add(new ReferenceEnrichmentEntry
        {
            PaperId = "p", Lookups = { new ReferenceLookupLog { Service = ReferenceAnswers.Crossref, Url = "https://example.org", Status = "fetched" } },
        });
        for (int i = 0; i < 2; i++)
            audit.References.Add(new ReferenceEnrichmentEntry { PaperId = "a" + i, Skipped = ReferenceEnrichmentText.ArxivNoVenue });
        string text = ReferenceEnrichmentText.Sentence(audit, "included study", "included studies");
        Assert.Contains("The other 2 were not looked up, because they came from arXiv, which gives the full author list, and their arXiv entries name no journal or proceedings to complete them from.", text);

        audit.References.RemoveAt(2);
        // Run b0ead76c (issue #965): with one reason for all of them, no count stands after the colon.
        string one = ReferenceEnrichmentText.Sentence(audit, "included study", "included studies");
        Assert.Contains("The other one was not looked up, because it came from arXiv", one);
        Assert.DoesNotContain(": 1 because", one);

        audit.References.Add(new ReferenceEnrichmentEntry { PaperId = "b", Skipped = "it has no DOI" });
        Assert.Contains("were not looked up: 1 because it came from arXiv", ReferenceEnrichmentText.Sentence(audit, "included study", "included studies"));
    }
}
