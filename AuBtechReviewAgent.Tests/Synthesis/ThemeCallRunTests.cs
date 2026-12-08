using AuBtechReviewAgent;
using Xunit;
using static AuBtechReviewAgent.Tests.ThemeCallChecksTests;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Feature tests for issues #945 and #946: the theme call is driven through the fake model with the sentences of run
/// 07eda61c as the issues quote them, and each check sends the subsection back within the call's shared soft budget.
/// </summary>
public class ThemeCallRunTests
{
    private const string Opening = "Safety and fault-tolerance mechanisms appear in agentic frameworks [7]. Consensus protocols tolerate Byzantine nodes in controlled settings [2], while generated tests target driver code [3].";
    private const string Closing = "Agents behaved unsafely in real-tool settings [5]. " + TaxonomyGap;

    private static string Answer(string text) => System.Text.Json.JsonSerializer.Serialize(new { heading = "x", text, leftOut = Array.Empty<int>() });

    private static Task<(SynthesisSection? Section, ThemeCoverage Coverage)> Write(FakeChatService model, ReviewEvidence evidence) =>
        ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map safety and fault tolerance in agentic AI", evidence, evidence.Themes[0], 1, referenceCount: 7);

    [Fact]
    public async Task TheRunsCitedReadingAndRepeatedGapAreSentBackAndTheThemeIsKept()
    {
        var model = new FakeChatService()
            .Returns(Answer(Opening + " " + TogetherIndicate + "\n\n" + Closing + " " + RemainingGap))
            .Returns(Answer(Opening + "\n\n" + Closing + " No framework pairs local-first deployment with enterprise-grade security [4]."))
            .Returns(Answer(Opening + "\n\n" + Closing + " Whether the two can be combined is not yet tested."));

        var (section, coverage) = await Write(model, RunEvidence(figureFor5: false));

        Assert.Equal(3, model.Prompts.Count);
        Assert.Contains(ReviewWriter.SayItOnceRule(WritingProfile.Systematic), model.Prompts[0]);
        Assert.Contains("Together these indicate", model.Prompts[1]);
        Assert.Contains("says again what the sentence before it says", model.Prompts[2]);
        Assert.EndsWith("Whether the two can be combined is not yet tested.", section!.Text);
        Assert.Collection(coverage.WritingNotes!,
            n => Assert.StartsWith("The subsection was sent back for the review's own reading cited to one study, or an uncited claim that the studies agree (1 of 2)", n),
            n => Assert.StartsWith("The subsection was sent back for a sentence that says the one before it again (2 of 2)", n));
    }

    [Fact]
    public async Task TheRunsComparativeWithoutAFigureAndItsWhoReportedWhatSentenceAreSentBack()
    {
        string fixedFigures = "The evaluation evidence contrasts 100% consensus accuracy with up to 33% Byzantine nodes in controlled settings [2] with unsafe behavior in 38% of real-tool episodes [5].";
        var model = new FakeChatService()
            .Returns(Answer(HighRates + " " + ReportedBy + " Safety is enforced at the protocol level [7], and a design gap remains in local-first deployment [4]."))
            .Returns(Answer(fixedFigures + " " + ReportedBy + " Safety is enforced at the protocol level [7], and a design gap remains in local-first deployment [4]."))
            .Returns(Answer(fixedFigures + " Generated tests raised coverage by 40 to 90 % [3]. Safety is enforced at the protocol level [7], and a design gap remains in local-first deployment [4]."));

        var (section, coverage) = await Write(model, RunEvidence(figureFor5: true));

        Assert.Contains(ReviewWriter.VerifiedFigureRule(WritingProfile.Systematic), model.Prompts[0]);
        Assert.Contains("high unsafe behavior rates", model.Prompts[1]);
        Assert.Contains("is reported by [5]", model.Prompts[2]);
        Assert.Contains("40 to 90 %", section!.Text);
        Assert.Equal(2, coverage.WritingNotes!.Count);
    }

    [Fact]
    public async Task ARepeatTheModelKeepsWritingIsKeptWithANoteSoTheThemeIsNeverLost()
    {
        string repeated = Opening + "\n\n" + Closing + " " + "No framework pairs local-first deployment with enterprise-grade security [4].";
        var model = new FakeChatService().Returns(Answer(repeated)).Returns(Answer(repeated)).Returns(Answer(repeated));

        var (section, coverage) = await Write(model, RunEvidence(figureFor5: false));

        Assert.Equal(repeated, section!.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was kept after 2 send-backs with a sentence that says the one before it again"));
    }

    [Fact]
    public async Task AnUncitedClaimThatTheStudiesAgreeIsSentBackThenLeftOutInCode()
    {
        // Issue #1174: the El-Attar rerun 983144f1 wrote such a sentence in a theme, with no citation.
        const string agree = "These studies agree that combining model types addresses limitations of single-model approaches.";
        string text = Opening + " " + agree + "\n\n" + Closing;
        var model = new FakeChatService().Returns(Answer(text)).Returns(Answer(text)).Returns(Answer(text));

        var (section, coverage) = await Write(model, RunEvidence(figureFor5: false));

        Assert.Contains("claims that the studies agree but cites none of them", model.Prompts[1]);
        Assert.DoesNotContain("These studies agree", section!.Text);
        Assert.StartsWith(Opening, section.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection claimed agreement between results without a citation; the sentence was left out in code"));
    }
}
