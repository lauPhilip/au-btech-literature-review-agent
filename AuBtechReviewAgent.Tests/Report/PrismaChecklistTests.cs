using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The PRISMA 2020 checklist appendix (every item, where it is reported and an honest status) and the statement on what
/// the tool does not assess (items 12 to 14), both written in code, and the PRISMA 2020 for Abstracts checklist of a
/// structured abstract (issue #1030).
/// </summary>
public class PrismaChecklistTests
{
    private static readonly string[] AllItems =
    {
        "1", "2", "3", "4", "5", "6", "7", "8", "9", "10a", "10b", "11", "12", "13a", "13b", "13c", "13d", "13e", "13f", "14",
        "15", "16a", "16b", "17", "18", "19", "20a", "20b", "20c", "20d", "21", "22", "23a", "23b", "23c", "23d", "24a", "24b", "24c",
        "25", "26", "27",
    };

    private static PrismaChecklistFacts Full() => new()
    {
        Title = "Agent loops: a systematic review", HasResearchQuestions = true, HasSynthesisMethods = true, HasCertainty = true,
        IncludedStudies = 4, HasEvidenceMap = true, ExtractionTable = "Table A.2", AppraisalTable = "Table A.3", SearchTable = "Table A.4",
        HasProtocol = true, FundingDeclared = true, HasEvidenceLimitations = true, HasReviewLimitations = true, HasImplications = true, HasFutureResearch = true,
    };

    private static ChecklistRow Row(IReadOnlyList<ChecklistRow> rows, string item) => rows.Single(r => r.Item == item);

    [Fact]
    public void EveryItemAndSubItemHasOneRowInPrismaOrder()
    {
        Assert.Equal(AllItems, PrismaChecklist.Rows(Full()).Select(r => r.Item));
        Assert.Equal(AllItems, PrismaChecklist.Rows(new PrismaChecklistFacts()).Select(r => r.Item));
        Assert.Equal(AllItems, PrismaChecklist.Rows(Full() with { Brief = true }).Select(r => r.Item));
    }

    [Fact]
    public void ARapidBriefSaysWhereItDiffersAndListsTheSixPrismaRrItems()
    {
        var brief = PrismaChecklist.Rows(Full() with { Title = "Agent loops", Brief = true });
        Assert.Equal(("Summary", ChecklistStatus.InPart), (Row(brief, "2").Where, Row(brief, "2").Status));
        Assert.Equal(RapidBriefText.GapsHeading, Row(brief, "23a").Where);
        Assert.Contains("names the report a rapid review", Row(brief, "1").Reason);
        Assert.Equal(Row(PrismaChecklist.Rows(Full()), "3"), Row(brief, "3"));

        var rr = PrismaRrChecklist.Rows(new PrismaRrFacts { ScreeningOnFile = true, EveryRecordTwice = true, Shortcuts = 6 });
        Assert.Equal(new[] { "RR1", "RR2", "RR3", "RR4", "RR5", "RR6" }, rr.Select(r => r.Item));
        Assert.Contains("it fired, so every record was screened twice", rr[0].Reason);
        Assert.Equal(ChecklistStatus.NotDone, PrismaRrChecklist.Rows(new PrismaRrFacts())[1].Status);
        Assert.Equal(("", ChecklistStatus.NotDone), (rr[2].Where, rr[2].Status));
        var told = PrismaRrChecklist.Rows(new PrismaRrFacts { AudienceGiven = true })[2];
        Assert.Equal((PaperLatex.ScopeHeading, ChecklistStatus.InPart), (told.Where, told.Status));
        string tex = PrismaRrChecklist.Latex(rr, "tab:A.10", PaperLatex.Escape);
        Assert.Contains(@"\caption{" + PrismaRrChecklist.Caption + @"}\label{tab:A.10}", tex);
        Assert.Contains(@"Stevens, Hersi, Garritty, Hartling, Shea, Stewart, Welch \& Tricco (2024)", tex);
    }

    [Theory]
    [InlineData("12")]
    [InlineData("13e")]
    [InlineData("14")]
    [InlineData("20b")]
    [InlineData("20c")]
    [InlineData("21")]
    public void WhatTheToolDoesNotDoIsNeverClaimedAndSaysWhy(string item)
    {
        var row = Row(PrismaChecklist.Rows(Full()), item);

        Assert.Equal(ChecklistStatus.NotDone, row.Status);
        Assert.NotEqual("", row.Reason);
        Assert.Contains(MethodsSectionWriter.NotAssessedHeading, row.Where);
    }

    [Fact]
    public void Item13dPointsToTheSwimSubsectionAsWellAsToTheSynthesisMethods()
    {
        var row = Row(PrismaChecklist.Rows(Full()), "13d");

        Assert.Equal(ReportHeadings.SynthesisMethods + " (Methodology), " + ReportHeadings.Swim + " (Methodology), " + MethodsSectionWriter.NotAssessedHeading + " (Methodology)", row.Where);
        Assert.Equal(ChecklistStatus.Reported, row.Status);
        var none = Row(PrismaChecklist.Rows(Full() with { HasSynthesisMethods = false }), "13d");
        Assert.DoesNotContain("SWiM", none.Where); // a run with no synthesis has no SWiM subsection to point to
    }

    [Theory]
    [InlineData("Agent loops: a systematic review", true)]
    [InlineData("Fault Diagnosis with Large Language Models: A Systematic Literature Review", true)]
    [InlineData("Digital twins in farming: a systematic mapping study", true)]
    [InlineData("Robots in care: a systematic scoping review", true)]
    [InlineData("Agent loops: a pilot systematic search", false)]
    [InlineData("A review of systematic errors", false)]
    public void TheTitleCountsWhenItNamesAnyKindOfSystematicReview(string title, bool names)
    {
        var expected = names ? ChecklistStatus.Reported : ChecklistStatus.InPart;
        Assert.Equal(expected, Row(PrismaChecklist.Rows(Full() with { Title = title }), "1").Status);
        Assert.Equal(expected, Row(AbstractChecklist.Rows(new AbstractChecklistFacts { Title = title }), "1").Status);
    }

    [Fact]
    public void AFullRunNamesItsSectionsAndTables()
    {
        var rows = PrismaChecklist.Rows(Full());

        Assert.Equal(ChecklistStatus.Reported, Row(rows, "1").Status);
        Assert.Contains(ReportHeadings.ResearchQuestions, Row(rows, "4").Where);
        Assert.Equal(ReportHeadings.Search + " (Methodology), Table A.4", Row(rows, "7").Where);
        Assert.Equal("Table A.3", Row(rows, "18").Where);
        Assert.Contains("Table A.2", Row(rows, "17").Where);
        Assert.Equal(ChecklistStatus.Reported, Row(rows, "15").Status);
        Assert.Equal(ChecklistStatus.InPart, Row(rows, "13f").Status);
        Assert.Equal(ReportHeadings.CertaintyTable + " (" + ReportHeadings.Results + ")", Row(rows, "20d").Where);
        Assert.Equal(ChecklistStatus.InPart, Row(rows, "2").Status);
        var structured = Row(PrismaChecklist.Rows(Full() with { AbstractTable = "Table A.5" }), "2");
        Assert.Equal(ChecklistStatus.Reported, structured.Status);
        Assert.Equal("Abstract, Table A.5", structured.Where);
        Assert.Equal(ChecklistStatus.Authors, Row(rows, "24a").Status);
        Assert.Equal(ChecklistStatus.Authors, Row(rows, "26").Status);
        Assert.Equal(ChecklistStatus.Reported, Row(rows, "25").Status);
    }

    [Fact]
    public void AnEmptyRunMarksWhatIsMissingInsteadOfClaimingIt()
    {
        var rows = PrismaChecklist.Rows(new PrismaChecklistFacts { Title = "Agent loops" });

        Assert.Equal(ChecklistStatus.InPart, Row(rows, "1").Status);
        foreach (string item in new[] { "9", "10a", "10b", "11", "17", "18", "19" })
            Assert.Equal(ChecklistStatus.NotApplicable, Row(rows, item).Status);
        foreach (string item in new[] { "13a", "13f", "15", "20d", "22", "23b", "23d", "24b", "24c" })
            Assert.Equal(ChecklistStatus.NotDone, Row(rows, item).Status);
        Assert.Equal(ChecklistStatus.Authors, Row(rows, "25").Status);
        Assert.Equal(ChecklistStatus.InPart, Row(rows, "7").Status);
        Assert.All(rows.Where(r => r.Status is not ChecklistStatus.Reported), r => Assert.NotEqual("", r.Reason));
    }

    [Theory]
    [InlineData(false, true, "23d", ChecklistStatus.InPart, "the directions for future research could not be written, and the paper says so in its place")]
    [InlineData(true, false, "23d", ChecklistStatus.InPart, "the implications for practice and policy could not be written")]
    [InlineData(true, true, "23d", ChecklistStatus.NotDone, "the implications for practice and policy could not be written, and the paper says so in its place; the directions for future research")]
    [InlineData(false, false, "23b", ChecklistStatus.NotDone, "the limitations of the evidence could not be written")]
    public void APartThatCouldNotBeWrittenIsNamedAndNotReported(bool implicationsUnwritten, bool futureUnwritten, string item, ChecklistStatus status, string reason)
    {
        var facts = Full() with
        {
            HasImplications = !implicationsUnwritten, ImplicationsUnwritten = implicationsUnwritten,
            HasFutureResearch = !futureUnwritten, FutureResearchUnwritten = futureUnwritten,
            HasEvidenceLimitations = item != "23b", EvidenceLimitationsUnwritten = item == "23b",
        };
        var row = Row(PrismaChecklist.Rows(facts), item);

        Assert.Equal(status, row.Status);
        Assert.Contains(reason, row.Reason);
        Assert.True(ReviewWriter.IsUnwrittenPart(ReviewWriter.ClosingPartUnwrittenText("directions for future research")));
        Assert.False(ReviewWriter.IsWrittenPart(ReviewWriter.ClosingPartUnwrittenText("implications")));
        Assert.True(ReviewWriter.IsWrittenPart("Field trials should test certification."));
    }

    [Fact]
    public void TheTableIsEscapedLinksWhatItNamesAndCarriesAStatusPerRow()
    {
        var rows = PrismaChecklist.Rows(Full());
        string tex = PrismaChecklist.Latex(rows, "tab:A.5", PaperLatex.Escape);

        Assert.Contains(@"\caption{PRISMA 2020 checklist}\label{tab:A.5}", tex);
        Assert.Contains("25 & Support & " + PaperLatex.Escape(ReportHeadings.Funding) + @" (Declarations) & Reported\\ \addlinespace", tex);
        Assert.Contains("12 & Effect measures & " + ReportHeadings.NotAssessed + " (Methodology) & Not done by the tool: the findings were synthesised in words", tex);
        Assert.Contains("26 & Competing interests & " + ReportHeadings.CompetingInterests + " (Declarations) & For the authors: only the authors can declare them", tex);
        Assert.Contains(ReportHeadings.Search + @" (Methodology), Table~\ref{tab:A.4}", tex);
        Assert.Contains(@"PRISMA 2020 flow diagram (Figure~\ref{fig:flow})", tex);
        Assert.Contains(ReportHeadings.EvidenceMap + @" (Table~\ref{tab:evidence-map})", tex);
        Assert.Equal(rows.Count, tex.Split(@"\\ \addlinespace").Length - 1);
    }

    [Fact]
    public void TheNotAssessedStatementNamesEachItemTheToolDoesNotCarryOut()
    {
        string text = MethodsSectionWriter.NotAssessed(sensitivityCheck: false);

        Assert.Contains("did not compute effect measures (PRISMA 2020 item 12)", text);
        Assert.Contains("without a meta-analysis", text);
        Assert.Contains("(items 13d and 13e)", text);
        Assert.Contains("No sensitivity analysis was run (item 13f)", text);
        Assert.Contains("was not assessed (item 14)", text);
        Assert.DoesNotContain(ReportHeadings.Certainty, text);
    }

    [Fact]
    public void WithACertaintyRatingTheStatementNamesTheSensitivityCheckInsteadOfDenyingIt()
    {
        string text = MethodsSectionWriter.NotAssessed(sensitivityCheck: true);

        Assert.Contains("described under " + ReportHeadings.Certainty + " (item 13f)", text);
        Assert.DoesNotContain("No sensitivity analysis", text);
    }

    [Theory]
    [InlineData(4, true, true, true)]
    [InlineData(1, false, false, false)]
    [InlineData(0, true, false, true)]
    public void TheAbstractChecklistMapsTheTwelveItemsAndClaimsNothingTheRunDidNotDo(int studies, bool dated, bool appraised, bool funded)
    {
        var rows = AbstractChecklist.Rows(new AbstractChecklistFacts
        {
            Title = "Agent loops: a systematic review", SearchDated = dated, IncludedStudies = studies, Appraised = appraised, FundingDeclared = funded,
        });

        Assert.Equal(Enumerable.Range(1, 12).Select(i => i.ToString()), rows.Select(r => r.Item));
        Assert.Equal("Methods (Abstract)", Row(rows, "3").Where);
        Assert.Equal(dated ? ChecklistStatus.Reported : ChecklistStatus.InPart, Row(rows, "4").Status);
        Assert.Equal(studies == 0 ? ChecklistStatus.NotApplicable : appraised ? ChecklistStatus.Reported : ChecklistStatus.NotDone, Row(rows, "5").Status);
        Assert.Equal(studies == 0 ? ChecklistStatus.Reported : ChecklistStatus.InPart, Row(rows, "7").Status);
        Assert.Equal(funded ? ChecklistStatus.Reported : ChecklistStatus.Authors, Row(rows, "11").Status);
        Assert.Equal(ChecklistStatus.Authors, Row(rows, "12").Status);
        Assert.All(rows.Where(r => r.Status is not ChecklistStatus.Reported), r => Assert.NotEqual("", r.Reason));
        string tex = AbstractChecklist.Latex(rows, "tab:A.6", PaperLatex.Escape);
        Assert.Contains(@"\caption{PRISMA 2020 for Abstracts checklist}\label{tab:A.6}", tex);
        Assert.Equal(12, tex.Split(@"\\ \addlinespace").Length - 1);
        Assert.True(AbstractChecklist.IsStructured("Objectives: A.\n\nMethods: B."));
        Assert.False(AbstractChecklist.IsStructured("We reviewed 25 sources."));
    }
}
