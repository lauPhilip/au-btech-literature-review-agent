using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1131: the concept map is told which result figures the answers and the discussion already give (run 6e46fb61
/// gave 92.3% in the answer to RQ4 and again in the map). A box that gives one is sent back, and on the last try the
/// figure is taken out in code and kept on file. A new file, because ArtifactAndProseTests is near the 300-line limit.
/// </summary>
public class ArtifactPlacedFiguresTests
{
    private static string Map(string third) => $$"""
        {"format":"concept-map","title":"Diagnosis","caption":"Concepts from the themes.",
         "nodes":[{"id":"A","label":"Knowledge graph construction [1]"},{"id":"B","label":"Fault diagnosis agents [2]"},{"id":"C","label":"{{third}} [3]"}],
         "edges":[{"from":"A","to":"C","label":"enables"},{"from":"B","to":"C","label":"improves"}]}
        """;

    private static Task<ReviewArtifact> BuildAsync(FakeChatService chat, IReadOnlyCollection<string>? placed) =>
        ArtifactBuilder.BuildAsync(chat, ArtifactKinds.ConceptMap, "", "objective", "results [1] [2] [3]", "[1] - A\n[2] - B\n[3] - C", 3, placed);

    [Fact]
    public async Task ABoxWithAFigureTheAnswersGiveIsSentBack()
    {
        var chat = new FakeChatService().Returns(Map("92.3% diagnostic accuracy")).Returns(Map("Diagnostic accuracy"));
        var art = await BuildAsync(chat, new[] { "92.3%", "14" });

        Assert.Contains("RESULT FIGURES ALREADY GIVEN IN THE ANSWERS AND THE DISCUSSION: 14, 92.3%.", chat.Prompts[0]);
        Assert.Contains("the box \"92.3% diagnostic accuracy [3]\" gives 92.3%", chat.Prompts[1]);
        Assert.Equal("Diagnostic accuracy [3]", art.Nodes[2].Label);
        Assert.Null(art.FiguresTakenOut);
    }

    [Fact]
    public async Task OnTheLastTryTheFigureIsTakenOutOfTheBoxAndKeptOnFile()
    {
        var chat = new FakeChatService().RespondsWith(_ => Map("Accuracy of 92.3 % in diagnosis"));
        var art = await BuildAsync(chat, new[] { "92.3%" });

        Assert.Equal("Accuracy of in diagnosis [3]", art.Nodes[2].Label);
        Assert.Equal("92.3% from \"Accuracy of 92.3 % in diagnosis [3]\"", Assert.Single(art.FiguresTakenOut!));
    }

    [Fact]
    public async Task WithoutPlacedFiguresThePromptAndTheBoxesAreAsBefore()
    {
        var chat = new FakeChatService().Returns(Map("92.3% diagnostic accuracy"));
        var art = await BuildAsync(chat, null);

        Assert.DoesNotContain("RESULT FIGURES ALREADY GIVEN", chat.Prompts[0]);
        Assert.Single(chat.Prompts);
        Assert.Equal("92.3% diagnostic accuracy [3]", art.Nodes[2].Label);
    }
}
