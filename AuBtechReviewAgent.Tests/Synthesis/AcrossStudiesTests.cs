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

    [Theory]
    [InlineData("Smith found a loop [1], and Jones found a gate [2]. Lee reported a log [3]; Kim built a replay [4].", 4)]
    [InlineData("A simulation found lower annual costs for robots [1], and a field survey found farmers valued saved labour time [2]. Lee reported a log [3], and Kim built a replay [4]. Park measured energy use [5].", 5)]
    [InlineData("Smith found a loop [1], whereas Jones found a gate [2]. Lee reported a log [3], and Kim also built a replay [4].", 0)]
    [InlineData("Smith found a loop [1], and Jones found a gate [1]. Lee reported a log [3].", 0)]
    public void SentencesThatJoinSingleStudySummariesWithAndCountAsTheirClauses(string text, int run)
    {
        var runs = ReviewWriter.OneStudyRuns(text);
        Assert.Equal(run, runs.Count == 0 ? 0 : runs[0].Count);
        Assert.Equal(new[] { "Smith found a loop [1]", "Jones found a gate [2]." }, ReviewWriter.JoinedSummaries("Smith found a loop [1], and Jones found a gate [2]."));
        Assert.Single(ReviewWriter.JoinedSummaries("Smith and Jones found a loop [1, 2]."));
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

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 4).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025)." }).ToList(),
        Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Logs", Sources = new[] { 1, 2, 3, 4 } } },
    };

    private const string Compared = "Logging helps recovery in the studies that tried it [1, 2]. Two studies that replay logs report faster recovery [3, 4], while the one that only stores them does not [1].";

    [Fact]
    public async Task AThemeThatListsIsSentBackOnceAndTheComparisonIsKept()
    {
        var evidence = Evidence();
        var model = new FakeChatService().Returns($$"""{"heading":"Logs","text":"{{Listing}}"}""").Returns($$"""{"heading":"Logs","text":"{{Compared}}"}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map logging", evidence, evidence.Themes[0], 1, referenceCount: 4);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("Lead each paragraph with the finding across the studies", model.Prompts[0]);
        Assert.Contains("4 sentences in a row each report one different study", model.Prompts[1]);
        Assert.Equal(Compared, section!.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was sent back for a walk through the studies one at a time (1 of 2)"));
        Assert.DoesNotContain(coverage.WritingNotes!, n => n.Contains("kept although"));
    }

    [Fact]
    public async Task AThemeThatStillListsAfterTheSendBackIsKeptWithANote()
    {
        var evidence = Evidence();
        var model = new FakeChatService().Returns($$"""{"heading":"Logs","text":"{{Listing}}"}""").Returns($$"""{"heading":"Logs","text":"{{Listing}}"}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map logging", evidence, evidence.Themes[0], 1, referenceCount: 4);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Equal(Listing, section!.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was kept although it still walks through the studies one at a time: 4 sentences in a row"));
    }
}
