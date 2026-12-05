using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #988: the method text promises that an answer resting on a secondary study is marked, so the certainty table
/// marks the reviews among the studies behind each answer.
/// </summary>
public class SecondaryCertaintyTests
{
    private static CertaintyQuestion Q(int[] cited, params CertaintyTheme[] themes) =>
        new(1, "RQ1", "How are agents tested?", "Pipelines gain coverage [1, 3].", cited, themes);

    [Fact]
    public void TheReviewsBehindAnAnswerAreListedWhetherCitedOrFromItsThemes()
    {
        var sources = new[] { new CertaintySource(1, true, false, false, null), new CertaintySource(3, false, false, false, null, Secondary: true),
            new CertaintySource(4, false, false, false, null, Secondary: true) };

        var cited = EvidenceCertainty.Assess(Q(new[] { 1, 3 }), sources, CertaintyRule.Default, CertaintyWords.Systematic);
        Assert.Equal(new[] { 3 }, cited.Secondary);

        var viaTheme = EvidenceCertainty.Assess(Q(new[] { 1 }, new CertaintyTheme("T1", "Testing", new[] { 1, 4 })), sources, CertaintyRule.Default, CertaintyWords.Systematic);
        Assert.Equal(new[] { 4 }, viaTheme.Secondary);
    }

    [Fact]
    public void AnAnswerWithoutAReviewMarksNone()
    {
        var a = EvidenceCertainty.Assess(Q(new[] { 1 }), new[] { new CertaintySource(1, true, false, false, null) }, CertaintyRule.Default, CertaintyWords.Systematic);
        Assert.Empty(a.Secondary);
    }

    [Fact]
    public void TheSystematicReviewMarksAReviewByItsTitleAndTheTableNamesIt()
    {
        var extractions = new List<StudyExtraction>
        {
            new() { ReferenceNumber = 1, Title = "Testing agents on a test bench", StudyType = "experiment", AppraisalCategory = "quantitative_nonrandomized", EvidenceBasis = "full text" },
            new() { ReferenceNumber = 3, Title = "Agentic testing: a systematic review", StudyType = "systematic review", AppraisalCategory = "not_empirical", EvidenceBasis = "full text" },
        };
        var sources = SystematicCertainty.Sources(null, extractions);
        Assert.False(sources.Single(s => s.Reference == 1).Secondary);
        Assert.True(sources.Single(s => s.Reference == 3).Secondary);

        var report = new PrismaReport { ResearchAnswers = { new ResearchAnswer { Number = 1, Question = "How are agents tested?", Answer = "Pipelines gain coverage [1, 3]." } } };
        var file = SystematicCertainty.Assess(report, null, extractions)!;
        Assert.Equal(new[] { 3 }, file.Answers[0].Secondary);
        Assert.Equal("secondary study:", CertaintyLatex.SecondaryLabel(file.Answers[0]));
        Assert.Contains(@"2 (\cite{ref1,ref3}) \newline secondary study: \cite{ref3}", CertaintyLatex.Table(file));
    }

    [Fact]
    public void TheLabelCountsTheReviewsAndIsNullWithoutThem()
    {
        Assert.Null(CertaintyLatex.SecondaryLabel(new CertaintyAssessment()));
        Assert.Equal("secondary studies:", CertaintyLatex.SecondaryLabel(new CertaintyAssessment { Secondary = { 2, 3 } }));
    }
}
