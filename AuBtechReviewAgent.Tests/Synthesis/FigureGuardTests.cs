using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #452: a result figure appears in its theme, the abstract and one place after the results; the future research
/// and the conclusion use none. The guard sends an answer back at most twice, then keeps it, and both are on file.
/// Issue #1128: the writing steps are told which figures are already placed, and a theme that gives a figure an earlier
/// theme gave is sent back, pinned by a fake run with one figure offered to two themes.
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
    public void NumbersInNamesOrGluedToLettersAreNotFigures()
    {
        var figures = ReviewWriter.ResultFigures("Agents built on Llama 3 reached Level 3 autonomy in Phase 2 trials, and version 2 cut errors by 12 % [1].");
        Assert.Equal(new[] { "12" }, figures);
        // A count after an opener, a percentage or a decimal after a name, and a sentence-initial count stay figures.
        Assert.Equal(new[] { "0.8", "12", "40", "7" }, ReviewWriter.ResultFigures("Across 12 studies, Llama 0.8 scored higher. In 40 cases GPT 7 % fewer errors [2].").OrderBy(f => f));
        // Issue #1190: a number with a letter glued after it is a name or a decade, not a figure; a fold written 10x stays one.
        Assert.Equal(new[] { "10", "95" }, ReviewWriter.ResultFigures("Accuracy was in the mid-to-high 90s on 3D, 2.5D and 5G data, 95 % in one trial and 10x faster [3].").OrderBy(f => f));
    }

    [Fact]
    public void AFigureMayAppearInOnePlaceAfterTheResults()
    {
        Assert.Null(ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("answer 1", "Agents find 34 % more [1]."), ("the discussion", "Coverage matters.") }));
        Assert.StartsWith("the discussion uses 34%, a result figure answer 1 already gives",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("answer 1", "Agents find 34 % more [1]."), ("the discussion", "The 34 % gain matters.") }));
        Assert.StartsWith("answer 2 uses 40",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("answer 1", "Coverage grew 40-90 % [2]."), ("answer 2", "It grew 40 % [2].") }));
        Assert.StartsWith("the conclusion uses 90%, a result figure",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("the conclusion", "Gains of up to 90 % make testing worth it.") }, null, new[] { "the conclusion" }));
        Assert.StartsWith("the implications uses 34%, a result figure an earlier section already gives",
            ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("the implications", "Teams can expect 34 % more [1].") }, new[] { "Agents find 34 % more [1]." }));
        Assert.Null(ReviewWriter.FigurePlacementProblem(Results, "", new[] { ("the conclusion", "Teams in 2026 should test agents.") }, null, new[] { "the conclusion" }));
        // Issue #1184 (Kozak 460d00ba): "14 kWh" and "14 percent" are two figures, not one given twice.
        Assert.Null(ReviewWriter.FigurePlacementProblem("Farms used 14 kWh a day [1]. Costs fell 14 percent [2].", "",
            new[] { ("answer 1", "Costs fell 14 percent [2]."), ("the discussion", "Farms used 14 kWh a day [1].") }));
        Assert.Equal(new[] { "14", "14%", "40%", "90%" }, ReviewWriter.FigureKeys("14 kWh, 14 percent and 40-90 % [1].").OrderBy(f => f, StringComparer.Ordinal));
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
        Assert.Contains("RESULT FIGURES THE THEMES GIVE (each may be given once more after the results: in one answer or in the discussion, never in both and never in two answers):\n- Testing: 34%, 40%, 90%", model.Prompts[0]);
        Assert.Equal(3, model.Prompts.Count);
        Assert.Contains("the discussion uses 34%, a result figure answer 1 already gives", model.Prompts[1]);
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
            "Agents add coverage [2], and in 2026 agents found 34 % more rare scenarios [1].", Evidence(), 2, notes.Add);

        Assert.Contains(ReviewWriter.FigureRule, model.Prompts[0]);
        Assert.Contains("RESULT FIGURES ALREADY GIVEN AFTER THE RESULTS (give none of them again: leave the figure out of the sentence and keep the sentence, so every research question keeps its answer):\n- the discussion: 34%\n", model.Prompts[0]);
        Assert.Contains("the conclusion uses 90%, a result figure", model.Prompts[1]);
        Assert.Equal("Testing agents are worth adopting, with care.", closing!.Conclusion);
        Assert.StartsWith("The closing call was sent back for a repeated result figure (1 of 2): the conclusion uses 90%", Assert.Single(notes));
    }

    private static string Theme(string text) => System.Text.Json.JsonSerializer.Serialize(new { heading = "x", text, leftOut = Array.Empty<int>() });

    [Fact]
    public async Task AFigureOneThemeGivesIsSentBackFromTheNextAndTheDecisionIsOnFile()
    {
        var evidence = new ReviewEvidence
        {
            Sources = Enumerable.Range(1, 2).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
            Themes = new[]
            {
                new EvidenceTheme { Id = "T1", Name = "Safety tests", Description = "How agents are tested.", Sources = new[] { 1 } },
                new EvidenceTheme { Id = "T2", Name = "Audits", Description = "How agent actions are audited.", Sources = new[] { 2 } },
            },
            BaseFacts = "2 studies.",
        };
        const string clean = "Audits logged every tool call the agents made [2].";
        var model = new FakeChatService()
            .Returns(Theme("Agents passed 75 % of the safety tests [1]."))
            .Returns(Theme("Audits caught 75 % of the unsafe tool calls [2]."))
            .Returns(Theme(clean));

        var (sections, coverage) = await ReviewWriter.WriteThemesAsync(model, WritingProfile.Systematic, "Map agent safety", evidence, 2, parallelism: 1);

        Assert.Equal(3, model.Prompts.Count);
        Assert.DoesNotContain("RESULT FIGURES OTHER THEMES ALREADY GIVE", model.Prompts[0]);
        Assert.Contains("RESULT FIGURES OTHER THEMES ALREADY GIVE (a figure from the results belongs in one theme; do not give these again: state the finding without the figure, and never point to that theme in its place):\n- Safety tests: 75%", model.Prompts[1]);
        Assert.Contains("the subsection gives a result figure another theme already gives: 75% (given under \"Safety tests\")", model.Prompts[2]);
        Assert.Contains("leave it out here and state the finding without it. Never point to that theme in its place", model.Prompts[2]);
        Assert.Equal(new[] { "Agents passed 75 % of the safety tests [1].", clean }, sections.Select(x => x.Text));
        Assert.Null(coverage[0].WritingNotes);
        Assert.StartsWith("The subsection was sent back for a result figure another theme already gives (1 of 2)", Assert.Single(coverage[1].WritingNotes!));
    }
}
