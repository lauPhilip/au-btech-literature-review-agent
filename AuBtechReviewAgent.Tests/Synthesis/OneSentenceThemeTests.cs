using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1010, run f1029d7e: the theme "Human-in-the-Loop Oversight" (3 studies) came back as one sentence, a claim and a
/// colon and then one clause per study, while the other themes had two paragraphs each. It is now sent back once.
/// </summary>
public class OneSentenceThemeTests
{
    private const string RunTheme = "The studies converge on embedding human oversight as a control layer: Aleena is designed to support alignment without replacing human decision-making [1], a CI/CD quality-assurance framework incorporates a risk-proportionate human-in-the-loop gate [2], and the ASTELD framework reports that LangGraph supports checkpointing [3].";
    private const string TwoParagraphs = "Human oversight is placed as a gate before risky agent actions [2, 3]. A CI/CD framework stops a release at a human gate when the risk is high [2].\n\nTogether the studies treat oversight as a checkpoint, not a constant watch [2, 3].";

    [Fact]
    public void TheRunsThemeIsSentBack()
    {
        string problem = ReviewWriter.OneSentenceThemeProblem(RunTheme, 3, WritingProfile.Systematic)!;
        Assert.StartsWith("the subsection is one sentence for 3 studies, so it has no reading of its own.", problem);
        Assert.Contains("end on what they show together", problem);
    }

    [Theory]
    [InlineData(TwoParagraphs, 3)]
    [InlineData("Supervisors restart failed agent steps [1].", 1)]
    [InlineData("Supervisors restart failed agent steps [1], while audits only log them [2].", 2)]
    [InlineData("", 3)]
    public void ALongerThemeOrAOneStudyThemePasses(string text, int sources) =>
        Assert.Null(ReviewWriter.OneSentenceThemeProblem(text, sources, WritingProfile.Systematic));

    [Fact]
    public async Task TheThemeWriterSendsItBackOnceAndKeepsTheRepair()
    {
        var evidence = ThemeShapeTests.Evidence(3);
        string Json(string text) => System.Text.Json.JsonSerializer.Serialize(new { heading = "x", text, leftOut = Array.Empty<int>() });
        string repaired = "Human oversight is placed as a gate before risky agent actions [2, 3]. Aleena supports alignment without replacing human decisions [1].\n\nTogether the studies keep a human at the decision point [1, 2, 3].";
        var model = new FakeChatService().Returns(Json(RunTheme)).Returns(Json(repaired));

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "goal", evidence, evidence.Themes[0], 1, referenceCount: 3);

        Assert.Contains("is one sentence for 3 studies", model.Prompts[1]);
        Assert.StartsWith("Human oversight is placed as a gate", section!.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was sent back for a theme of several sources in one sentence"));
    }
}
