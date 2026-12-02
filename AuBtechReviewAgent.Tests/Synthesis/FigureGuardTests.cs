using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #452: a result figure appears in its theme, the abstract and one place after the results; the future research
/// and the conclusion use none. The guard sends an answer back at most twice, then keeps it, and both are on file.
/// </summary>
public class FigureGuardTests
{
    private const string Results = "Testing agents found 34 % more rare scenarios [1]. Coverage grew by 40-90 % [2].";

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 2).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = "2 studies.",
    };

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Testing", Text = Results },
    };

    [Fact]
    public void ResultFiguresLeaveOutYearsNamesCountsAndMarkers()
    {
        var figures = ReviewWriter.ResultFigures("Since 2023, GPT-4 and Llama3 agents found 34 % and 0.82 more faults in 2 studies [12].", "2 studies.");
        Assert.Equal(new[] { "0.82", "34" }, figures.OrderBy(f => f));
    }

    // Issue #814: FsCheck shrank to "1,000 per cent" and to a range ending in "1,000%"; both were read as "1,000", which no
    // count the code writes can equal, so a count written with a separator was a new figure or an unknown number.
    [Theory]
    [InlineData("Adoption rose by 1,000 per cent in the trials.", "1000")]
    [InlineData("Accuracy ranged from 2–1,000% in the trials.", "1000|2")]
    [InlineData("The search returned 12,345,678 records.", "12345678")]
    [InlineData("The search returned 1,234.5 hours.", "1234.5")]
    [InlineData("Effects of 0,5 and 1,2345 were seen.", "0,5|1,2345")]
    public void ANumberWithThousandsSeparatorsReadsAsItsValue(string sentence, string values)
    {
        var expected = values.Split('|').OrderBy(v => v, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, ReviewWriter.NumbersIn(sentence).OrderBy(v => v, StringComparer.Ordinal));
        Assert.Equal(expected, ReviewWriter.ResultFigures(sentence).OrderBy(v => v, StringComparer.Ordinal));
    }

    [Fact]
    public void AKnownCountWithASeparatorIsNotAFigureButAYearWithOneIs()
    {
        Assert.Empty(ReviewWriter.ResultFigures("The search identified 1,234 records.", "Records identified: 1234."));
        Assert.Equal(new[] { "2019" }, ReviewWriter.ResultFigures("The search identified 2,019 records in 2019."));
    }

    [Fact]
    public void NumbersInNamesWrittenWithASpaceAreNotFigures()
    {
        var figures = ReviewWriter.ResultFigures("Agents built on Llama 3 reached Level 3 autonomy in Phase 2 trials, and version 2 cut errors by 12 % [1].");
        Assert.Equal(new[] { "12" }, figures);
        // A count after an opener, a percentage or a decimal after a name, and a sentence-initial count stay figures.
        Assert.Equal(new[] { "0.8", "12", "40", "7" }, ReviewWriter.ResultFigures("Across 12 studies, Llama 0.8 scored higher. In 40 cases GPT 7 % fewer errors [2].").OrderBy(f => f));
    }

    [Fact]
    public void AFigureMayAppearInOnePlaceAfterTheResults()
    {
        Assert.Null(ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("answer 1", "Agents find 34 % more [1]."), ("the discussion", "Coverage matters.") }));
        Assert.StartsWith("the discussion uses 34, a result figure answer 1 already gives",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("answer 1", "Agents find 34 % more [1]."), ("the discussion", "The 34 % gain matters.") }));
        Assert.StartsWith("answer 2 uses 40",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("answer 1", "Coverage grew 40-90 % [2]."), ("answer 2", "It grew 40 % [2].") }));
        Assert.StartsWith("the conclusion uses 90, a result figure",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("the conclusion", "Gains of up to 90 % make testing worth it.") }, null, new[] { "the conclusion" }));
        Assert.StartsWith("the implications uses 34, a result figure an earlier section already gives",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("the implications", "Teams can expect 34 % more [1].") }, new[] { "Agents find 34 % more [1]." }));
        Assert.Null(ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("the conclusion", "Teams in 2026 should test agents.") }, null, new[] { "the conclusion" }));
    }

    private static string Json(string text, params string[] answers) => System.Text.Json.JsonSerializer.Serialize(new { answers, text });

    [Fact]
    public async Task TheDiscussionIsSentBackTwiceThenKeptAndBothAreOnFile()
    {
        const string repeating = "Agents find 34 % more rare scenarios than manual testing [1].";
        var model = new FakeChatService()
            .Returns(Json(repeating, "Agents find 34 % more rare scenarios [1]."))
            .Returns(Json(repeating, "Agents find 34 % more rare scenarios [1]."))
            .Returns(Json(repeating, "Agents find 34 % more rare scenarios [1]."));
        var notes = new List<string>();

        var result = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "agent testing", "Map agent testing", Sections, Evidence(), 2,
            notes.Add, new[] { "What do testing agents find?" }, null);

        Assert.Contains("A figure from the results (a number, percentage or effect size) is given in at most one answer", model.Prompts[0]);
        Assert.Equal(3, model.Prompts.Count);
        Assert.Contains("the discussion uses 34, a result figure answer 1 already gives", model.Prompts[1]);
        Assert.Equal(repeating, result.Text);
        Assert.Equal(3, notes.Count);
        Assert.StartsWith("The discussion call was sent back for a repeated result figure (1 of 2)", notes[0]);
        Assert.StartsWith("The discussion call was kept after 2 send-backs with a repeated result figure", notes[2]);
    }

    [Fact]
    public async Task SoftChecksShareOneBudgetSoTheDiscussionAndItsAnswersAreNeverLostToThem()
    {
        // Each soft check had its own budget of two send-backs, so a figure and a reading problem together used up all three
        // tries and the discussion failed, with its answers. Now they share one budget: two send-backs, then kept.
        const string text = "Agents find 34 % more rare scenarios than manual testing [1]. The absence of conflict between these results points to consistent directional benefits.";
        var model = new FakeChatService()
            .Returns(Json(text, "Agents find 34 % more rare scenarios [1]."))
            .Returns(Json(text, "Agents find 34 % more rare scenarios [1]."))
            .Returns(Json(text, "Agents find 34 % more rare scenarios [1]."));
        var notes = new List<string>();

        var result = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "agent testing", "Map agent testing", Sections, Evidence(), 2,
            notes.Add, new[] { "What do testing agents find?" }, null);

        Assert.Equal(3, model.Prompts.Count);
        Assert.Equal("Agents find 34 % more rare scenarios than manual testing [1].", result.Text); // the uncited agreement is left out in code
        Assert.Equal(new[] { "Agents find 34 % more rare scenarios [1]." }, result.Answers);
        Assert.Contains(notes, n => n.StartsWith("The discussion call was kept after 2 send-backs with a repeated result figure"));
        Assert.Contains(notes, n => n.StartsWith("The discussion call was kept after 2 send-backs with a retold result, an agreement"));
    }

    private static string Closing(string conclusion) => System.Text.Json.JsonSerializer.Serialize(new
    {
        limitations = "The evidence rests on two studies.",
        implications = "Teams should test agents before release.",
        futureResearchPoints = new[] { new { point = "Field trials of testing agents are missing.", population = "field", outcome = "missing" } },
        conclusion,
    });

    [Fact]
    public async Task AConclusionWithAResultFigureIsSentBack()
    {
        var model = new FakeChatService()
            .Returns(Closing("Coverage grew by up to 90 % with testing agents [2]."))
            .Returns(Closing("Testing agents are worth adopting, with care."));
        var notes = new List<string>();

        var closing = await ReviewWriter.WriteClosingAsync(model, WritingProfile.Systematic, "agent testing", "Map agent testing", "Included: 2.", Sections,
            "Agents add coverage [2].", Evidence(), 2, notes.Add);

        Assert.Contains(ReviewWriter.FigureRule, model.Prompts[0]);
        Assert.Contains("the conclusion uses 90, a result figure", model.Prompts[1]);
        Assert.Equal("Testing agents are worth adopting, with care.", closing!.Conclusion);
        Assert.StartsWith("The closing call was sent back for a repeated result figure (1 of 2): the conclusion uses 90", Assert.Single(notes));
    }
}
