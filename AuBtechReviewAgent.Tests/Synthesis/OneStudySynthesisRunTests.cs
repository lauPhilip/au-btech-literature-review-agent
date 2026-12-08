using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #967, the one-study case as run b0ead76c met it, step by step with a fake model that answers as the run did:
/// the codebook gets one theme from one study's two codes, the discussion loses the uncited "essential" sentence and is
/// told the evidence is one study, and the concept map loses the sentence that was its ninth box.
/// </summary>
public class OneStudySynthesisRunTests
{
    private static string Json(string text) => System.Text.Json.JsonSerializer.Serialize(new { text });

    [Fact]
    public async Task OneStudysTwoCodesBecomeOneTheme()
    {
        var codes = new List<ThematicCode>
        {
            new() { Id = "C1", Reference = 1, Label = "adaptive planning improves fault tolerance" },
            new() { Id = "C2", Reference = 1, Label = "damage-aware test policies" },
        };
        var chat = new FakeChatService()
            .Returns("""{"themes":[{"name":"Adaptive planning","description":"d","codes":["C1"]},{"name":"Test policies","description":"d","codes":["C2"]}],"unassigned":[]}""")
            .Returns("""{"themes":[{"name":"Adaptive damage-aware test planning","description":"d","codes":["C1","C2"]}],"unassigned":[]}""");

        var (themes, unplaced) = await ThematicSynthesis.BuildCodebookAsync(chat, "objective", codes, 8);

        Assert.Contains("All the codes come from one study, so group them into exactly one theme", chat.Prompts[0]);
        Assert.Contains("all the codes come from one study, so give exactly one theme.", chat.Prompts[1]);
        var theme = Assert.Single(themes);
        Assert.Equal(new[] { "C1", "C2" }, theme.CodeIds);
        Assert.Empty(unplaced);
    }

    [Fact]
    public async Task TheDiscussionOnOneStudyIsHedgedAndTheUncitedEssentialIsDropped()
    {
        var sections = new List<SynthesisSection>
        {
            new() { Field = "synthesis-1", Heading = "Adaptive planning", Text = "Adaptive policies found more faults than fixed schedules [1]." },
        };
        string reply = $"Adaptive policies found more faults than fixed schedules [1]. {OneStudyOverclaimTests.Essential} {OneStudyOverclaimTests.Demonstrates}";
        var model = new FakeChatService().RespondsWith(_ => Json(reply));
        var notes = new List<string>();

        string discussion = await ReviewWriter.WriteDiscussionAsync(model, WritingProfile.Systematic, "fault tolerance", "Map adaptive testing",
            sections, OneStudyOverclaimTests.Evidence(1), 1, notes.Add);

        Assert.Contains("The themes rest on one study only", model.Prompts[0]);
        Assert.Contains(model.Prompts, p => p.Contains("YOUR PREVIOUS ANSWER WAS REJECTED: the discussion: \"" + OneStudyOverclaimTests.Essential + "\" says \"essential\""));
        Assert.DoesNotContain("essential", discussion);
        Assert.Contains("[1]", discussion);
        Assert.Contains(notes, n => n.Contains("was dropped in code") && n.Contains("\"essential\""));
        Assert.Contains(notes, n => n.StartsWith("In the discussion, a cited sentence was kept although it says \"demonstrates\""));
    }

    [Fact]
    public async Task TheSameDiscussionOnSeveralStudiesGetsTheOldPromptAndNoThinCheck()
    {
        var sections = new List<SynthesisSection>
        {
            new() { Field = "synthesis-1", Heading = "Adaptive planning", Text = "Adaptive policies found more faults than fixed schedules [1, 2]." },
        };
        string reply = "Adaptive policies suit systems whose faults shift over time [1, 2]. Human oversight is essential for safe testing.";
        var model = new FakeChatService().RespondsWith(_ => Json(reply));

        string discussion = await ReviewWriter.WriteDiscussionAsync(model, WritingProfile.Systematic, "fault tolerance", "Map adaptive testing",
            sections, OneStudyOverclaimTests.Evidence(2), 2, _ => { });

        Assert.DoesNotContain("rest on one study", model.Prompts[0]);
        Assert.Single(model.Prompts);
        Assert.Equal(reply, discussion);
    }

    [Fact]
    public async Task TheConceptMapsSentenceBoxIsSentBackAndLeftOutOnTheLastTry()
    {
        string map = $$"""
            {"title":"Adaptive testing","caption":"c","nodes":[
             {"id":"A","label":"Adaptive planning [1]"},{"id":"B","label":"Damage-aware test policies [1]"},
             {"id":"C","label":"{{OneStudyOverclaimTests.Box9}}"}],
             "edges":[{"from":"A","to":"B","label":"produces"},{"from":"B","to":"C","label":"leads to"}]}
            """;
        var chat = new FakeChatService().RespondsWith(_ => map);

        var art = await ArtifactBuilder.BuildAsync(chat, ArtifactKinds.ConceptMap, "", "objective", "results [1]", "[1] - A", 1);

        Assert.Null(art.Error);
        Assert.Contains("short concept of at most 8 words", chat.Prompts[0]);
        Assert.Contains("has 17 words; a box names a concept in at most 8 words", chat.Prompts[1]);
        Assert.Equal(new[] { "Adaptive planning [1]", "Damage-aware test policies [1]" }, art.Nodes.Select(n => n.Label));
        var edge = Assert.Single(art.Edges);
        Assert.Equal(("n1", "n2"), (edge.From, edge.To));
        Assert.StartsWith("A simulation study [1] demonstrates", Assert.Single(art.DroppedBoxes));
    }
}
