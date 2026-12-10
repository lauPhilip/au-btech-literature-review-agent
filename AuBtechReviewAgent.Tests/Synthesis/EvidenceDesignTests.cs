using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #847: the systematic review's evidence carries each source's design and the certainty of each answer, rated before the answers exist.</summary>
public class EvidenceDesignTests
{
    private static StudyExtraction Study(int reference, string type, string category) =>
        new() { ReferenceNumber = reference, StudyType = type, AppraisalCategory = category, EvidenceBasis = "full text" };

    private static ThematicCodebook Book(params int[] studies)
    {
        var book = new ThematicCodebook();
        book.Themes.Add(new Theme { Id = "T1", Name = "Recovery", Studies = studies.ToList(), Questions = new List<string> { "RQ1" } });
        return book;
    }

    private static List<IncludedPaperMetricRow> Records(params int[] refs) =>
        refs.Select(r => new IncludedPaperMetricRow { ReferenceNumber = r, ApaCitation = $"Author {r} (2025)." }).ToList();

    [Fact]
    public void EachSourceCarriesWhetherItsDesignCannotShowCause()
    {
        var extractions = new List<StudyExtraction> { Study(1, "cross-sectional survey", "quantitative_descriptive"), Study(2, "controlled experiment", "quantitative_nonrandomized") };

        var evidence = SystematicEvidence.Build(Book(1, 2), Records(1, 2, 3), new List<ReferencedPaper>(), extractions);

        Assert.True(evidence.CannotShowCause(1));
        Assert.False(evidence.CannotShowCause(2));
        Assert.Null(evidence.CannotShowCause(3));
        Assert.Null(evidence.CannotShowCause(99));
        Assert.True(evidence.DesignsKnown);
    }

    [Fact]
    public void WithoutAnyExtractionNoDesignIsKnown()
    {
        var evidence = SystematicEvidence.Build(Book(1), Records(1), new List<ReferencedPaper>(), new List<StudyExtraction>());
        Assert.False(evidence.DesignsKnown);
    }

    [Fact]
    public void WithoutQuestionsNoAnswerIsRated()
    {
        var evidence = SystematicEvidence.Build(Book(1), Records(1), new List<ReferencedPaper>(), new List<StudyExtraction> { Study(1, "survey", "quantitative_descriptive") });
        Assert.Null(evidence.AnswerCertainty);
    }

    [Fact]
    public void EachQuestionIsRatedFromTheThemesMappedToIt()
    {
        var extractions = new List<StudyExtraction> { Study(1, "position paper", "not_empirical"), Study(2, "position paper", "not_empirical") };

        var evidence = SystematicEvidence.Build(Book(1, 2), Records(1, 2), new List<ReferencedPaper>(), extractions, new[] { "How do agents recover?", "Who pays?" });

        Assert.Equal(new[] { "RQ1", "RQ2" }, evidence.AnswerCertainty!.Select(c => c.Question));
        Assert.Equal("very low", evidence.AnswerCertainty![0].Level); // not empirical: starts at low, and two studies are too few (#1450)
        Assert.Null(evidence.AnswerCertainty[1].Level); // no theme is mapped to it, so there is nothing to rate
    }
}
