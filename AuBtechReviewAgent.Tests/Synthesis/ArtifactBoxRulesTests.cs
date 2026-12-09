using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1161: a diagram box cites at most three studies (the citation-load rule), and a concept-map box has at least
/// one link. Tasarsu 26fb8662 drew a box citing nine studies and four boxes with no link. Both are sent back; on the last
/// try the map is kept as it is, so no box and no citation is lost in code. A new file, because ArtifactAndProseTests is
/// near the 300-line limit.
/// </summary>
public class ArtifactBoxRulesTests
{
    private static string Map(string firstCites = "1", bool linkThird = true, string third = "Hardware verification") => $$"""
        {"format":"concept-map","title":"Discovery","caption":"Concepts from the themes.",
         "nodes":[{"id":"A","label":"Evolutionary program search [{{firstCites}}]"},{"id":"B","label":"Language-model mutation [2]"},{"id":"C","label":"{{third}} [3]"}],
         "edges":[{"from":"A","to":"B","label":"uses"}{{(linkThird ? ",{\"from\":\"B\",\"to\":\"C\",\"label\":\"is evaluated by\"}" : "")}}]}
        """;

    private static Task<ReviewArtifact> BuildAsync(FakeChatService chat) =>
        ArtifactBuilder.BuildAsync(chat, ArtifactKinds.ConceptMap, "", "objective", "results [1] [2] [3] [4] [5]", "[1] - A\n[2] - B\n[3] - C\n[4] - D\n[5] - E", 5);

    [Fact]
    public async Task ABoxThatCitesMoreThanThreeStudiesIsSentBack()
    {
        var chat = new FakeChatService().Returns(Map("1, 2, 4, 5")).Returns(Map());
        var art = await BuildAsync(chat);

        Assert.Contains("at most three studies", chat.Prompts[0]);
        Assert.Contains("the box \"Evolutionary program search [1, 2, 4, 5]\" cites 4 studies; a box cites at most 3", chat.Prompts[1]);
        Assert.Equal("Evolutionary program search [1]", art.Nodes[0].Label);
    }

    [Fact]
    public async Task ABoxWithNoLinkIsSentBackAndKeptOnTheLastTry()
    {
        var chat = new FakeChatService().RespondsWith(_ => Map(linkThird: false));
        var art = await BuildAsync(chat);

        Assert.Contains("the box \"Hardware verification [3]\" has no link", chat.Prompts[1]);
        Assert.Equal(3, art.Nodes.Count);
        Assert.Null(art.Error);
    }

    [Fact]
    public async Task AMapThatKeepsTheRulesIsTakenAtOnce()
    {
        var chat = new FakeChatService().Returns(Map("1, 2"));
        var art = await BuildAsync(chat);

        Assert.Single(chat.Prompts);
        Assert.Equal(2, art.Edges.Count);
    }
    [Fact]
    public async Task TwoBoxesForTheSameConceptAreSentBackAndMergedOnTheLastTry()
    {
        var chat = new FakeChatService().RespondsWith(_ => Map(third: "Language model mutations"));
        var art = await BuildAsync(chat);

        Assert.Contains("the boxes \"Language-model mutation [2]\" and \"Language model mutations [3]\" name the same concept", chat.Prompts[1]);
        Assert.Equal(new[] { "Evolutionary program search [1]", "Language-model mutation [2]" }, art.Nodes.Select(n => n.Label));
        Assert.Equal(("n1", "n2"), Assert.Single(art.Edges.Select(e => (e.From, e.To))));
        Assert.StartsWith("Language model mutations [3] (the same concept as", Assert.Single(art.DroppedBoxes));
    }
}
