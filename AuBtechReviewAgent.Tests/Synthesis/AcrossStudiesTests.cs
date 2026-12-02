using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #846: a theme that lists its studies one at a time is a summary, not a synthesis.</summary>
public class AcrossStudiesTests
{
    private const string Listing = "Smith found a loop [1]. Jones found a gate [2]. Lee reported a log [3]. Kim built a replay [4].";

    [Fact]
    public void FourSentencesOnFourDifferentStudiesInARowAreAListingRun()
    {
        var run = Assert.Single(ReviewWriter.OneStudyRuns(Listing));
        Assert.Equal(4, run.Count);
        Assert.StartsWith("4 sentences in a row each report one different study", ReviewWriter.AcrossStudiesProblem(Listing, WritingProfile.Systematic));
        Assert.Contains("sources", ReviewWriter.AcrossStudiesProblem(Listing, new WritingProfile { Source = "source", Sources = "sources" })!);
    }

    [Fact]
    public void ThreeSentencesOrAComparisonAmongThemAreNotARun()
    {
        Assert.Null(ReviewWriter.AcrossStudiesProblem("Smith found a loop [1]. Jones found a gate [2]. Lee reported a log [3].", WritingProfile.Systematic));
        Assert.Null(ReviewWriter.AcrossStudiesProblem("Smith found a loop [1]. Jones found a gate [2]. Two others agree [3, 4]. Kim built a replay [5]. Lee added a log [6].", WritingProfile.Systematic));
    }

    [Fact]
    public void AnUncitedSentenceBreaksARunBecauseItIsUsuallyTheWritersOwnComparison()
    {
        const string text = "Smith found a loop [1]. Jones found a gate [2]. The two differ in how they recover. Lee reported a log [3]. Kim built a replay [4].";
        Assert.Empty(ReviewWriter.OneStudyRuns(text));
        // The same sentences without the comparison are one run of four.
        Assert.Single(ReviewWriter.OneStudyRuns("Smith found a loop [1]. Jones found a gate [2]. Lee reported a log [3]. Kim built a replay [4]."));
    }

    [Fact]
    public void TwoSentencesOnTheSameStudyInARowAreNotDifferentStudies()
    {
        // 1, 1, 2, 3 and 2, 3, 4, 5: the repeat ends the first run, so neither reaches four.
        Assert.Empty(ReviewWriter.OneStudyRuns("Smith found a loop [1]. It also found a gate [1]. Jones built a log [2]. Lee built a replay [3]."));
        Assert.Empty(ReviewWriter.OneStudyRuns("Smith found a loop [1]. Jones found a gate [2]. It also found a log [2]. Lee built a replay [3]. Kim built a map [4]."));
        // After the repeat, four different studies in a row are a run again.
        var run = Assert.Single(ReviewWriter.OneStudyRuns("Smith found a loop [1]. It also found a gate [1]. Jones built a log [2]. Lee built a replay [3]. Kim built a map [4]."));
        Assert.Equal(4, run.Count);
        Assert.StartsWith("It also found a gate", run[0]);
    }

    [Fact]
    public void ACheckSendsBackOnlyTheFirstTime()
    {
        var once = ReviewWriter.SendBackOnce(t => ReviewWriter.AcrossStudiesProblem(t, WritingProfile.Systematic));
        Assert.Null(once("Several studies recover through supervisors [1, 2]."));
        Assert.NotNull(once(Listing));
        Assert.Null(once(Listing));
    }

    [Fact]
    public void ThePromptRuleNamesTheFindingFirstTheReasonAndTheNumberCodeChecks()
    {
        string rule = ReviewWriter.AcrossStudiesRule(WritingProfile.Systematic);
        Assert.StartsWith("Lead each paragraph with the finding across the studies", rule);
        Assert.Contains("design, setting, population or year", rule);
        Assert.Contains("a run of 4 or more sentences", rule);
    }
}
