using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The report page's contents list and its citation-check filters (Components/Paper/ReportOutline.cs), and the
/// counts behind the stacked verdict bar (Components/Paper/VerdictTally.cs). Redesign step 8, issues #198 to #200.
/// </summary>
public class ReportOutlineTests
{
    private static PrismaReport Report(bool conclusion, params string[] themes)
    {
        var report = new PrismaReport { ConclusionItem = conclusion ? "We conclude [1]." : "" };
        for (int i = 0; i < themes.Length; i++)
            report.SynthesisSections.Add(new SynthesisSection { Field = $"synthesis-{i + 1}", Heading = themes[i], Text = "Text [1]." });
        return report;
    }

    [Fact]
    public void TheContentsListEverySectionInOrderWithTheThemesUnderSectionFour()
    {
        var outline = ReportOutline.Systematic(Report(true, "Guardrails", "Recovery"));

        Assert.Equal(new[]
        {
            "Abstract", "1 Introduction", "2 Methodology", "3 Included studies", "4 Results and synthesis",
            "4.1 Overview of the synthesis", "4.2 Guardrails", "4.3 Recovery", "5 Discussion", "6 Conclusion", "7 Declarations", "References", "Appendix",
        }, outline.Select(e => e.Label));
        Assert.Equal(new[] { "s4-1", "s4-2", "s4-3" }, outline.Where(e => e.Level == 2).Select(e => e.Id));
        Assert.Equal(outline.Count, outline.Select(e => e.Id).Distinct().Count());
        var living = ReportOutline.Systematic(Report(true, "Guardrails", "Recovery"), living: true);
        Assert.Equal(("Abstract", "Changes in this version", ReportOutline.LivingChangesId), (living[0].Label, living[1].Label, living[1].Id));
        Assert.Equal(outline.Count + 1, living.Count);

        var brief = ReportOutline.Brief(Report(false, "Guardrails", "Recovery")); // #1443: a rapid run's brief
        Assert.Equal(new[]
        {
            "Summary", "1 Scope", "2 How this overview was made", "3 Findings", "3.1 Guardrails", "3.2 Recovery", "4 Evidence table",
            "5 Gaps in the evidence", "6 Limitations", "7 Declarations", "8 Full method", "9 Included studies", "References", "Appendix",
        }, brief.Select(e => e.Label));
        Assert.Equal(brief.Count, brief.Select(e => e.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void TheFullAnswersCloseTheResultsWhenTheConclusionAnswersAsProse(bool prose, bool conclusion, bool listed)
    {
        var report = Report(conclusion, "Guardrails", "Recovery");
        report.ConclusionAnswersQuestions = prose;
        report.ResearchAnswers = new List<ResearchAnswer>
        {
            new() { Number = 1, Question = "Which guardrails?", Answer = "Supervisors stop unsafe actions [1]." },
            new() { Number = 2, Question = "Unanswered?", Answer = " " },
        };

        var outline = ReportOutline.Systematic(report);

        Assert.Equal(listed, outline.Any(e => e.Id == ReportOutline.AnswersId));
        Assert.Equal(listed ? 1 : 0, ReportOutline.ResultsAnswers(report).Count);
        if (listed)
        {
            var labels = outline.Select(e => e.Label).ToList();
            Assert.Equal(labels.IndexOf("4.3 Recovery") + 1, labels.IndexOf("4.4 Answers to the research questions"));
        }
    }

    [Fact]
    public void AnOlderRunWithoutAConclusionHasDeclarationsAsSectionSix()
    {
        var report = Report(false);
        var outline = ReportOutline.Systematic(report);

        Assert.DoesNotContain(outline, e => e.Id == ReportOutline.ConclusionId);
        Assert.Contains(outline, e => e.Label == "6 Declarations");
        Assert.Equal(6, ReportOutline.DeclarationsNumber(report));
    }

    [Fact]
    public void AThemeWithoutAHeadingIsNamedByItsNumber()
    {
        var outline = ReportOutline.Systematic(Report(true, " "));
        Assert.Contains(outline, e => e.Label == "4.2 Theme 1");
    }

    private static CitationSupportResult Check(string field, int sentence, int reference, string verdict, string basis = "full text") =>
        new() { Field = field, SentenceIndex = sentence, Reference = reference, Verdict = verdict, EvidenceBasis = basis };

    [Fact]
    public void TheFiltersPickTheirCitationsInReadingOrder()
    {
        var checks = new[]
        {
            Check("discussionItem", 0, 2, CitationSupportChecker.NotSupported),
            Check("synthesis-1", 1, 3, CitationSupportChecker.Partial),
            Check("synthesis-1", 0, 1, CitationSupportChecker.Supported, "abstract only"),
            Check("synthesisResultsItem", 0, 4, CitationSupportChecker.InsufficientEvidence, "abstract only"),
        };
        int Rank(string f) => CitationView.FieldRank(f, new[] { "synthesis-1" });

        Assert.Equal(new[] { 3, 2 }, ReportOutline.InOrder(checks, ReportOutline.Flagged, Rank).Select(c => c.Reference));
        Assert.Equal(new[] { 4, 1 }, ReportOutline.InOrder(checks, ReportOutline.AbstractOnly, Rank).Select(c => c.Reference));
        Assert.Equal(new[] { 4, 1, 3, 2 }, ReportOutline.InOrder(checks, ReportOutline.All, Rank).Select(c => c.Reference));
        Assert.Equal("Next flagged citation", ReportOutline.NextLabel(ReportOutline.Flagged));
        Assert.Equal("Next citation", ReportOutline.NextLabel(ReportOutline.All));
    }

    [Fact]
    public void TheVerdictTallyComeFromTheAuditAndReadAsOneSentence()
    {
        var counts = VerdictTally.From(new[]
        {
            Check("a", 0, 1, CitationSupportChecker.Supported),
            Check("a", 0, 2, CitationSupportChecker.Supported),
            Check("a", 1, 1, CitationSupportChecker.Partial),
            Check("a", 2, 1, CitationSupportChecker.NotSupported),
            Check("a", 3, 1, CitationSupportChecker.Unverifiable),
        });

        Assert.Equal(new VerdictTally(2, 1, 1, 0, 1), counts);
        Assert.Equal(5, counts.Total);
        Assert.Equal(2, counts.Flagged);
        Assert.Equal("Of 5 citations: 2 supported, 1 partly supported, 1 not supported, 1 could not be verified.", counts.Sentence());
    }

    [Fact]
    public void RemovedCitationsCountOnTheirOwnInTheTallyAndItsSentence()
    {
        var counts = VerdictTally.From(new[] { Check("a", 0, 1, CitationSupportChecker.Supported), Check("a", 1, 1, CitationSupportChecker.Partial) }, removed: 2);

        Assert.Equal(new VerdictTally(1, 1, 0, 0, 0, 2), counts);
        Assert.Equal((4, 1), (counts.Total, counts.Flagged));
        Assert.Equal("Of 4 citations: 1 supported, 1 partly supported, 0 not supported, 2 removed.", counts.Sentence());

        var stats = new ReviewStats { CitationsChecked = 10, CitationsSupported = 9, CitationsNotSupported = 1, CitationsRemoved = 3 };
        Assert.Equal(3, VerdictTally.From(stats).Removed);
        Assert.Equal("Of 13 citations: 9 supported, 0 partly supported, 1 not supported, 3 removed.", VerdictTally.From(stats).Sentence(13));
    }

    [Fact]
    public void TheDoneCardStillReadsTheRunsOwnTotal()
    {
        var stats = new ReviewStats { CitationsChecked = 60, CitationsSupported = 45, CitationsPartiallySupported = 9, CitationsNotSupported = 3, CitationsInsufficientEvidence = 2, CitationsUnverifiable = 1 };
        Assert.Equal("Of 60 citations: 45 supported, 9 partly supported, 3 not supported, 2 abstract only, 1 could not be verified.",
            VerdictTally.From(stats).Sentence(stats.CitationsChecked));
    }
}
