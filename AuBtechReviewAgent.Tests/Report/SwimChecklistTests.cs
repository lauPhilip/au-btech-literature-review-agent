using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>SWiM: the methods text names all nine items, and the table's statuses follow the run.</summary>
public class SwimChecklistTests
{
    private static SwimFacts Full => new()
    {
        Included = 6, Themes = 3, CodedStudies = 5, Uncoded = 1, HasSynthesisMethods = true, HasEvidenceMap = true, HasCertainty = true,
        HasEvidenceLimitations = true, HasReviewLimitations = true, ExtractionTable = "Table A.2", AppraisalTable = "Table A.3",
    };

    private static ChecklistRow Row(SwimFacts f, string item) => SwimChecklist.Rows(f).Single(r => r.Item == item);

    [Fact]
    public void NoReasonOffersTwoCausesJoinedByOrWhateverTheRun()
    {
        var runs = new[] { Full, Full with { Themes = 0 }, Full with { HasSynthesisMethods = false, HasEvidenceMap = false, HasCertainty = false },
            Full with { HasEvidenceLimitations = false, HasReviewLimitations = false } };
        foreach (var facts in runs)
            foreach (var row in SwimChecklist.Rows(facts))
                Assert.DoesNotMatch(@"(?:^|, | )or no ", row.Reason);
    }

    [Fact]
    public void ThereAreNineItemsInTheOrderOfSwim()
    {
        var rows = SwimChecklist.Rows(Full);
        Assert.Equal(Enumerable.Range(1, 9).Select(i => i.ToString()), rows.Select(r => r.Item));
        Assert.Equal("Grouping studies for synthesis", rows[0].Topic);
        Assert.Equal("Limitations of the synthesis", rows[8].Topic);
    }

    [Fact]
    public void TheMethodsNameEachItemOnceAndInOrder()
    {
        string text = SwimChecklist.Methods(Full);
        var items = Regex.Matches(text, @"SWiM item (\d),").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(Enumerable.Range(1, 9).Select(i => i.ToString()), items);
        Assert.Contains("Campbell et al., 2020", text);
        Assert.Contains("grouped by 3 descriptive themes", text);
        Assert.Contains("1 study was left out of the themes", text);
        Assert.Contains("Thomas and Harden (2008)", text);
    }

    [Fact]
    public void WhatTheToolDoesNotDoIsSaidSoInTheTextAndTheTable()
    {
        string text = SwimChecklist.Methods(Full);
        Assert.Contains("item 2, the standardised metric: none was used", text);
        Assert.Contains("item 5, the investigation of heterogeneity: none was made", text);
        Assert.Contains("no vote counting and no statistical test", text);
        foreach (var item in new[] { "2", "5" })
        {
            Assert.Equal(ChecklistStatus.NotDone, Row(Full, item).Status);
            Assert.NotEmpty(Row(Full, item).Reason);
        }
        Assert.Equal(ChecklistStatus.InPart, Row(Full, "4").Status);
        Assert.Contains("more than 5 studies", Row(Full, "4").Reason);
    }

    [Fact]
    public void CertaintyAndTheEvidenceMapAreClaimedOnlyWhenTheRunHasThem()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "6").Status);
        Assert.Contains("it was rated in code", SwimChecklist.Methods(Full));
        var none = Full with { HasCertainty = false, HasEvidenceMap = false };
        Assert.Equal(ChecklistStatus.NotDone, Row(none, "6").Status);
        Assert.Contains("it was not rated", SwimChecklist.Methods(none));
        Assert.Contains("there is no evidence map", SwimChecklist.Methods(none));
        Assert.DoesNotContain("Evidence Map", Row(none, "7").Where);
        Assert.Equal(ChecklistStatus.InPart, Row(Full, "7").Status);
    }

    [Fact]
    public void ARunWithoutThemesIsGroupedByTheOutlineAndSaysSo()
    {
        var f = Full with { Themes = 0, CodedStudies = 0, Uncoded = 0, HasEvidenceMap = false };
        Assert.Equal(ChecklistStatus.InPart, Row(f, "1").Status);
        string text = SwimChecklist.Methods(f);
        Assert.Contains("coded no themes", text);
        Assert.Contains("a narrative synthesis", text);
        Assert.DoesNotContain("Thomas and Harden", text);
        Assert.Contains("every coded study was placed in a theme", SwimChecklist.Methods(Full with { Uncoded = 0 }));
    }

    [Fact]
    public void ARunWithoutASynthesisReportsNothingOfOne()
    {
        var f = Full with { HasSynthesisMethods = false };
        foreach (var item in new[] { "3", "8" }) Assert.Equal(ChecklistStatus.NotDone, Row(f, item).Status);
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "3").Status);
    }

    [Fact]
    public void LimitationsAreClaimedOnlyWhereTheRunWroteThem()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "9").Status);
        var f = Full with { HasEvidenceLimitations = false, HasReviewLimitations = false };
        Assert.Equal(ChecklistStatus.InPart, Row(f, "9").Status);
        Assert.DoesNotContain(ReportHeadings.EvidenceLimitations, Row(f, "9").Where);
        Assert.Contains("nowhere else", SwimChecklist.Methods(f));
        Assert.Contains("limitations of the evidence and of the review process", SwimChecklist.Methods(Full));
    }

    [Fact]
    public void TheTableIsLatexWithTheReferenceOnce()
    {
        string tex = SwimChecklist.Latex(SwimChecklist.Rows(Full), "tab:A.7", PaperLatex.Escape).Replace(@"\allowbreak{}", "");
        Assert.Contains(@"\label{tab:A.7}", tex);
        Assert.Contains("SWiM items for the synthesis", tex);
        Assert.Single(Regex.Matches(tex, Regex.Escape("doi:10.1136/bmj.l6890")));
        Assert.Contains(@"Table~\ref{tab:A.2}", tex);
    }

    [Fact]
    public void FactsAreFilledFromTheCodebook()
    {
        var book = new ThematicCodebook();
        book.Themes.Add(new Theme { Id = "T1", Name = "n", Studies = { 1, 2 } });
        book.Uncoded.Add(new UncodedStudy(3, "why"));
        var f = SwimFacts.From(new ReviewState { ThematicSynthesis = book }, 3, true, true, false, true, false, "Table A.2", null);
        Assert.Equal((1, 1, 3), (f.Themes, f.Uncoded, f.Included));
        Assert.Equal(0, SwimFacts.From(null, 0, false, false, false, false, false, null, null).Themes);
    }

    [Fact]
    public void TheFactsOfAFinishedReportAreReadFromItsCodebookAndItsText()
    {
        var book = new ThematicCodebook();
        book.Themes.Add(new Theme { Id = "T1", Name = "n", Studies = { 1, 2 } });
        var report = new PrismaReport { SynthesisMethodsItem = "Thematic synthesis.", SynthesisSections = { new SynthesisSection { Field = "synthesis-1" } }, EvidenceLimitationsItem = "Few studies [1]." };

        var f = SwimFacts.ForReport(book, report, 2, hasCertainty: true, "Table A.2");
        Assert.True(f.HasSynthesisMethods && f.HasEvidenceMap && f.HasCertainty && f.HasEvidenceLimitations);
        Assert.False(f.HasReviewLimitations);
        Assert.Equal((1, 2, "Table A.2"), (f.Themes, f.Included, f.ExtractionTable));
        Assert.False(SwimFacts.ForReport(null, report, 2, false).HasEvidenceMap); // no themes, no map

        // The page and the API print the same text as main.tex, and none when the report has no synthesis methods.
        Assert.Equal(SwimChecklist.Methods(SwimFacts.ForReport(book, report, 2, true)), SwimFacts.MethodsText(book, report, 2, true));
        Assert.Null(SwimFacts.MethodsText(book, new PrismaReport(), 2, true));
    }
}
