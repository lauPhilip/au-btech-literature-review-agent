using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #807 (run eff15419): a sentence with the review's own reading across studies ("The remaining gap is ...",
/// "Together they indicate ...") cited one study, so it read as that study's finding. It is sent back, and the prompts say
/// such a sentence takes no citation.
/// </summary>
public class OwnReadingTests
{
    [Theory]
    [InlineData("The remaining gap is that the designs are heterogeneous, so the theme names mechanisms more than it compares outcomes [17].")]
    [InlineData("Together they indicate that fault tolerance is verified mathematically [17].")]
    [InlineData("The evaluation theme notes that heterogeneous designs name mechanisms without comparing outcomes [17].")]
    public void ACrossStudyClaimWithOneCitationIsSentBack(string sentence)
    {
        string text = "One study checks its design with TLA+ [17]. " + sentence;
        Assert.Contains(sentence.TrimEnd('.'), ReviewWriter.OwnReadingCitedProblem(text, "the subsection")!);
    }

    [Theory]
    [InlineData("The remaining gap is that the designs are heterogeneous.")]
    [InlineData("Together they indicate that fault tolerance is checked in two ways [3, 17].")]
    [InlineData("One study checks its design with TLA+ and reports no violation [17].")]
    public void ASentenceWithoutACitationWithSeveralOrWithoutAClaimAcrossStudiesPasses(string sentence) =>
        Assert.Null(ReviewWriter.OwnReadingCitedProblem(sentence, "the subsection"));

    [Fact]
    public void ADiscussionThatNamesATheThemeThatIsNotOneOfTheReviewsIsSentBack()
    {
        var themes = new[] { "Fault Tolerance and Resilience Mechanisms", "Empirical Evidence and Verification" };
        Assert.Null(ReviewWriter.UnknownThemeNamedProblem("The fault tolerance theme and the empirical evidence theme agree.", themes, "the discussion"));
        Assert.Null(ReviewWriter.UnknownThemeNamedProblem("Within this theme, the first theme and the other themes differ.", themes, "the discussion"));
        Assert.Contains("evaluation", ReviewWriter.UnknownThemeNamedProblem("The evaluation theme notes that designs differ.", themes, "the discussion")!);
    }

    [Fact]
    public void ThePromptsSayThatTheReviewsOwnReadingTakesNoCitation()
    {
        string rule = ReviewWriter.ClaimPerCitationRule(WritingProfile.Systematic);
        Assert.Contains("The remaining gap is", rule);
        Assert.Contains("takes no citation", rule);
    }

    [Fact]
    public async Task AThemeSubsectionWithACitedGapIsSentBackAndTheSendBackIsOnFile()
    {
        var evidence = ThemeShapeTests.Evidence(3);
        var model = new FakeChatService()
            .Returns("""{"heading":"x","text":"One study checks its design [1], and another does [2], while a third differs [3]. The remaining gap is that the designs are heterogeneous [1].","leftOut":[]}""")
            .Returns("""{"heading":"x","text":"One study checks its design [1], and another does [2], while a third differs [3]. The remaining gap is that the designs are heterogeneous.","leftOut":[]}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "goal", evidence, evidence.Themes[0], 1, referenceCount: 3);

        Assert.DoesNotContain("heterogeneous [1]", section!.Text);
        Assert.Contains("own reading across studies", model.Prompts[1]);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was sent back for the review's own reading cited to one study"));
    }
}
