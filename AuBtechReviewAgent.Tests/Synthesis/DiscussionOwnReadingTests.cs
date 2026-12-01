using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #807 (run eff15419): the discussion's "The evaluation theme notes that heterogeneous designs name mechanisms [17]"
/// cited one study for the review's reading and named a theme the review does not have. It is sent back.
/// </summary>
public class DiscussionOwnReadingTests
{
    private static string Json(string text) => System.Text.Json.JsonSerializer.Serialize(new { text });

    [Fact]
    public async Task ADiscussionThatNamesAThemeTheReviewDoesNotHaveIsSentBack()
    {
        var evidence = ThemeShapeTests.Evidence(3);
        string theme = evidence.Themes[0].Name;
        var sections = new List<SynthesisSection> { new() { Field = "synthesis-1", Heading = theme, Text = "Agents log calls [1, 2]." } };
        var notes = new List<string>();
        var model = new FakeChatService()
            .Returns(Json("Agents log calls [1, 2].\n\nThe evaluation theme notes that designs differ [2, 3]."))
            .Returns(Json("Agents log calls [1, 2].\n\nDesigns differ in how they log calls [3]."));

        string discussion = await ReviewWriter.WriteDiscussionAsync(model, WritingProfile.Systematic, "logging", "Map logging", sections, evidence, 3, notes.Add);

        Assert.Equal("Agents log calls [1, 2].\n\nDesigns differ in how they log calls [3].", discussion);
        Assert.Contains("names \"the evaluation theme\"", model.Prompts[1]);
        Assert.Contains(notes, n => n.Contains("not one of the review's"));
    }
}
