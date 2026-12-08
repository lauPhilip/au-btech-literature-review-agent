using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The AMSTAR 2 table: each status follows the ledger, and nothing claims more than the run did.</summary>
public class Amstar2ChecklistTests
{
    private static AmstarFacts Full => new()
    {
        HasQuestions = true, HasCriteria = true, HasProtocol = true, Databases = 3, ChainingDone = true,
        ScreenedRecords = 40, RecordsWithReason = 40, Included = 5, Extracted = 5, Appraised = 4, HasCertainty = true, FundingDeclared = true,
        SearchTable = "Table A.5", ExtractionTable = "Table A.2", AppraisalTable = "Table A.3",
    };

    private static AmstarRow Row(AmstarFacts f, string item) => Amstar2Checklist.Rows(f).Single(r => r.Item == item);

    [Fact]
    public void ThereAreSixteenItemsAndSevenCriticalDomains()
    {
        var rows = Amstar2Checklist.Rows(Full);
        Assert.Equal(Enumerable.Range(1, 16).Select(i => i.ToString()), rows.Select(r => r.Item));
        Assert.Equal(new[] { "2", "4", "7", "9", "11", "13", "15" }, rows.Where(r => r.Critical).Select(r => r.Item));
        Assert.All(rows, r => Assert.NotEmpty(r.Reason));
    }

    [Fact]
    public void NoRowIsYesExceptTheOneTheLedgerShows()
    {
        var yes = Amstar2Checklist.Rows(Full).Where(r => r.Status == AmstarStatus.Yes).Select(r => r.Item);
        Assert.Equal(new[] { "13" }, yes);
    }

    [Fact]
    public void SelectionByAModelAloneIsNoAndWithSomePersonCheckingIsPartialYes()
    {
        var alone = Row(Full, "5");
        Assert.Equal(AmstarStatus.No, alone.Status);
        Assert.Contains("no person checked a decision", alone.Reason);
        Assert.Contains("no second screening was run", alone.Reason);
        var twice = Row(Full with { DualScreened = 30, ScreeningKappa = 0.71 }, "5");
        Assert.Equal(AmstarStatus.No, twice.Status);
        Assert.Contains("kappa = 0.71", twice.Reason);
        Assert.Contains("not a second reviewer", twice.Reason);
        var human = Row(Full with { HumanReviewed = 8, HumanOverrides = 2 }, "5");
        Assert.Equal(AmstarStatus.PartialYes, human.Status);
        Assert.Contains("checked 8 screening decisions and changed 2", human.Reason);
    }

    [Fact]
    public void ExtractionIsNeverInDuplicate()
    {
        Assert.Equal(AmstarStatus.No, Row(Full, "6").Status);
        Assert.Equal(AmstarStatus.NotApplicable, Row(Full with { Included = 0 }, "6").Status);
    }

    [Fact]
    public void TheProtocolIsPartialYesBecauseItIsNotRegistered()
    {
        var row = Row(Full, "2");
        Assert.Equal(AmstarStatus.PartialYes, row.Status);
        Assert.Contains("not registered or published", row.Reason);
        Assert.Equal(AmstarStatus.No, Row(Full with { HasProtocol = false }, "2").Status);
    }

    [Fact]
    public void TheSearchIsPartialYesAtBestAndNamesWhatItLeftOut()
    {
        var row = Row(Full, "4");
        Assert.Equal(AmstarStatus.PartialYes, row.Status);
        Assert.Contains("no study registry, grey literature or expert", row.Reason);
        Assert.Contains("Table A.5", row.Where);
        Assert.Equal(AmstarStatus.No, Row(Full with { Databases = 1 }, "4").Status);
        Assert.Equal(AmstarStatus.No, Row(Full with { SearchTable = null }, "4").Status);
    }

    [Fact]
    public void TheListOfExcludedStudiesNeedsDecisionsOnFile()
    {
        Assert.Equal(AmstarStatus.PartialYes, Row(Full, "7").Status);
        Assert.Contains("all 40 screened records", Row(Full, "7").Reason);
        Assert.Equal(AmstarStatus.No, Row(Full with { ScreenedRecords = 0, RecordsWithReason = 0 }, "7").Status);
    }

    [Fact]
    public void TheAppraisalIsCountedFromTheStudiesThatHaveOne()
    {
        var row = Row(Full, "9");
        Assert.Equal(AmstarStatus.PartialYes, row.Status);
        Assert.Contains("4 of 5 studies", row.Reason);
        Assert.Equal(AmstarStatus.No, Row(Full with { Appraised = 0 }, "9").Status);
        Assert.Equal(AmstarStatus.NotApplicable, Row(Full with { Included = 0 }, "9").Status);
    }

    [Fact]
    public void RiskOfBiasInTheInterpretationIsYesOnlyWithACertaintyRating()
    {
        Assert.Equal(AmstarStatus.Yes, Row(Full, "13").Status);
        var row = Row(Full with { HasCertainty = false }, "13");
        Assert.Equal(AmstarStatus.No, row.Status);
        Assert.Contains("rated no answers", row.Reason);
    }

    [Fact]
    public void WhatNeedsAMetaAnalysisIsNotApplicableAndHeterogeneityAndFundingOfStudiesAreNo()
    {
        foreach (var item in new[] { "11", "12", "15" }) Assert.Equal(AmstarStatus.NotApplicable, Row(Full, item).Status);
        foreach (var item in new[] { "3", "10", "14" }) Assert.Equal(AmstarStatus.No, Row(Full, item).Status);
        Assert.Equal(AmstarStatus.PartialYes, Row(Full, "1").Status);
        Assert.Equal(AmstarStatus.No, Row(Full with { HasCriteria = false }, "1").Status);
    }

    [Fact]
    public void TheReviewsFundingIsPartialYesBecauseCompetingInterestsAreLeftToTheAuthors()
    {
        Assert.Equal(AmstarStatus.PartialYes, Row(Full, "16").Status);
        Assert.Equal(AmstarStatus.No, Row(Full with { FundingDeclared = false }, "16").Status);
    }

    [Fact]
    public void ARunWithoutStudiesClaimsNothingAboutThem()
    {
        var rows = Amstar2Checklist.Rows(Full with { Included = 0, Extracted = 0, Appraised = 0 });
        foreach (var item in new[] { "6", "9", "10", "13", "14" }) Assert.Equal(AmstarStatus.NotApplicable, rows.Single(r => r.Item == item).Status);
        Assert.Equal(AmstarStatus.NotApplicable, rows.Single(r => r.Item == "8").Status);
    }

    [Fact]
    public void TheLimitationsNameTheCriticalWeaknessesPlainly()
    {
        string text = Amstar2Checklist.CriticalWeaknesses(Amstar2Checklist.Rows(Full));
        Assert.Contains("no critical item of the review fails", text);
        Assert.DoesNotContain("critical weakness", text);
        Assert.Contains("The search used bibliographic databases only: a systematic run searches no study registry and no grey literature, and it consults no expert.", text);
        Assert.Contains("No meta-analysis was done", text);
        Assert.Contains("not registered or published", text);
        Assert.DoesNotContain("second person", text);
        string noProtocol = Amstar2Checklist.CriticalWeaknesses(Amstar2Checklist.Rows(Full with { HasProtocol = false }));
        Assert.Contains("the review has a critical weakness,", noProtocol);
        Assert.Contains("Item 2 (protocol established before the review, deviations justified): no protocol was recorded for this run.", noProtocol);
        Assert.DoesNotContain("not registered or published", noProtocol);
        string twoFail = Amstar2Checklist.CriticalWeaknesses(Amstar2Checklist.Rows(Full with { Databases = 1, HasCertainty = false }));
        Assert.Contains("the review has 2 critical weaknesses,", twoFail);
        Assert.Contains("Item 4 (comprehensive literature search strategy): only 1 database was searched.", twoFail);
        Assert.Contains("Item 13 ", twoFail);
        Assert.DoesNotContain("Item 5 ", twoFail);
        Assert.DoesNotContain("Item 11 ", twoFail);
    }

    [Fact]
    public void TheRobisDomainsAreFourSentencesThatFollowTheRun()
    {
        var domains = Amstar2Checklist.RobisDomains(Full);
        Assert.Equal(4, domains.Count);
        Assert.All(domains, d => Assert.EndsWith(".", d.Sentence));
        Assert.Contains("3 databases and the citations", domains[1].Sentence);
        Assert.Contains("no person checked one", domains[1].Sentence);
        Assert.Contains("a person checked 3 of the decisions", Amstar2Checklist.RobisDomains(Full with { HumanReviewed = 3 })[1].Sentence);
        Assert.Contains("without a certainty rating", Amstar2Checklist.RobisDomains(Full with { HasCertainty = false })[3].Sentence);
    }

    [Fact]
    public void TheTableNoteSaysInOneSentenceWhyThereIsNoOverallRating()
    {
        string tex = Amstar2Checklist.Latex(Amstar2Checklist.Rows(Full), Full, "tab:A.9", PaperLatex.Escape);
        string sentence = "The tool gives no overall confidence rating: AMSTAR 2's authors advise against a score, and the tool does not judge its own review.";
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(tex, System.Text.RegularExpressions.Regex.Escape(sentence)));
    }

    [Fact]
    public void TheTableIsLatexWithBothReferencesAndTheCriticalDomainsMarked()
    {
        string tex = Amstar2Checklist.Latex(Amstar2Checklist.Rows(Full), Full, "tab:A.9", PaperLatex.Escape).Replace(@"\allowbreak{}", "");
        Assert.Contains(@"\label{tab:A.9}", tex);
        Assert.Contains("Self-appraisal against AMSTAR 2", tex);
        Assert.Contains("doi:10.1136/bmj.j4008", tex);
        Assert.Contains("doi:10.1016/j.jclinepi.2015.06.005", tex);
        Assert.Contains("2* &", tex);
        Assert.Contains(@"Table~\ref{tab:A.5}", tex);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(tex, @"\\textit\{\d\.").Count);
    }

    [Fact]
    public void FactsAreFilledFromTheLedger()
    {
        var state = new ReviewState { ResearchQuestions = { "q" }, InclusionCriteria = "peer reviewed", ProtocolSha256 = "abc", HumanScreeningReviewRequested = true,
            Stats = { HumanReviewed = 4, HumanOverrides = 1, DualScreened = 6, ScreeningKappa = 0.5 } };
        state.Phases.Screening.Add(new ScreeningLog("p1", "t", "Include", "because", "c", "s"));
        state.Phases.Screening.Add(new ScreeningLog("p2", "t", "Exclude", " ", "c", "s"));
        state.Phases.Screening.Add(new ScreeningLog("p3", "t", "Error", "Not screened: the model call failed (timeout).", "c", "N/A"));
        state.Phases.Screening.Add(new ScreeningLog("p4", "t", "Excluded", "Excluded during post-retrieval pre-screening.", "c", "N/A") { ExclusionReason = ExclusionReasons.NotPeerReviewed });
        var f = AmstarFacts.From(state, 2, true, true, false, null, null, null);
        Assert.True(f.HasQuestions && f.HasCriteria && f.HasProtocol);
        Assert.Equal((2, 1, 1, 1, 4, 1), (f.ScreenedRecords, f.NotScreened, f.FilteredOut, f.RecordsWithReason, f.HumanReviewed, f.HumanOverrides));
        Assert.Contains("all 2 screened records with the decision, and 1 carry a reason; it also lists the 1 record the peer-review filter removed before screening and the 1 record that could not be screened", Amstar2Checklist.Rows(f).Single(r => r.Item == "7").Reason);
        Assert.Contains("it also lists the 3 records the peer-review filter removed before screening; the studies", Amstar2Checklist.Rows(Full with { FilteredOut = 3 }).Single(r => r.Item == "7").Reason);
        Assert.Equal(0.5, f.ScreeningKappa);
        Assert.False(AmstarFacts.From(new ReviewState(), 0, true, false, false, null, null, null).HasProtocol);
    }

    [Theory]
    [InlineData(false, true, "", "No: the run holds no research question")]
    [InlineData(true, false, "", "No: the run holds no inclusion criteria")]
    [InlineData(false, false, "", "No: the run holds no research question and no inclusion criteria")]
    [InlineData(false, false, "full", "No: the run holds no inclusion criteria")]
    [InlineData(false, true, "full", "Yes: the question was framed with PICOC and the inclusion and exclusion criteria are stated; every element of PICOC is given")]
    [InlineData(true, true, "partial", "Partial yes: the question was framed with SPIDER and the inclusion and exclusion criteria are stated; no design, evaluation or research type were given")]
    public void ItemOneNamesWhichPartIsMissingAndIsYesOnlyForAFullFrame(bool questions, bool criteria, string frame, string expected)
    {
        var picoc = new QuestionFrame("picoc", new[] { "population", "intervention", "comparison", "outcome", "context" }.ToDictionary(k => k, k => "x"));
        var spider = new QuestionFrame("spider", new Dictionary<string, string> { ["sample"] = "nurses", ["phenomenon"] = "alarms" });
        var row = Row(Full with { HasQuestions = questions, HasCriteria = criteria, Frame = frame switch { "full" => picoc, "partial" => spider, _ => null } }, "1");
        Assert.Equal(expected, Amstar2Checklist.StatusText(row));
        if (frame == "") Assert.DoesNotContain(" or ", row.Reason);
    }

    [Theory]
    [InlineData(0, "Table A.5", "No: no database was searched")]
    [InlineData(1, "Table A.5", "No: only 1 database was searched")]
    [InlineData(1, null, "No: only 1 database was searched and no search table was written")]
    [InlineData(0, null, "No: no database was searched and no search table was written")]
    [InlineData(3, null, "No: no search table was written")]
    public void ItemFourNamesWhichCauseIsTrue(int databases, string? table, string expected)
    {
        var row = Row(Full with { Databases = databases, SearchTable = table }, "4");
        Assert.Equal(expected, Amstar2Checklist.StatusText(row));
        Assert.DoesNotContain(" or ", row.Reason);
    }

    [Fact]
    public void NoReasonOffersTwoCausesJoinedByOrWhateverTheRun()
    {
        var runs = new[] { Full, Full with { HasQuestions = false }, Full with { HasCriteria = false, HasProtocol = false }, Full with { Databases = 1, SearchTable = null },
            Full with { Included = 0 }, Full with { Extracted = 0, Appraised = 0, HasCertainty = false, ScreenedRecords = 0, FundingDeclared = false } };
        foreach (var facts in runs)
            foreach (var row in Amstar2Checklist.Rows(facts).Where(r => r.Status == AmstarStatus.No))
                Assert.DoesNotMatch(@"(?:^|, | )or no ", row.Reason);
    }
}
