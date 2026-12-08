using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #962, run b0ead76c: both answers rested on one paper about test planning for semiconductor devices, and the
/// conclusion said "Agentic AI frameworks employ closed-loop safety planning mechanisms". An answer that rests on one
/// source, and the conclusion when every theme does, now name that source and its own setting instead.
/// </summary>
public class OneSourceTests
{
    private static ReviewEvidence Evidence(params int[][] themes) => new()
    {
        Sources = themes.SelectMany(t => t).Distinct().Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2026). Study {r}." }).ToList(),
        Themes = themes.Select((t, i) => new EvidenceTheme { Id = $"T{i + 1}", Name = $"Theme {i + 1}", Sources = t }).ToList(),
        BaseFacts = "1 study.",
    };

    private static readonly ReviewEvidence OneSource = Evidence(new[] { 1 }, new[] { 1 });
    private static readonly ReviewEvidence TwoSources = Evidence(new[] { 1 }, new[] { 2 });

    [Theory]
    [InlineData("Agentic AI frameworks employ closed-loop safety planning mechanisms [1].")]
    [InlineData("The reviewed frameworks rely on adaptive planning [1].")]
    [InlineData("Studies show that adaptive planning cuts test cost [1].")]
    [InlineData("Across the studies, planning is adaptive [1].")]
    [InlineData("The literature favours closed-loop planning [1].")]
    [InlineData("Fault-tolerant agent systems typically use checkpoints [1].")]
    public void ASentenceAboutTheFieldIsFound(string sentence) => Assert.Equal(sentence, ReviewWriter.FieldWideSentence(sentence));

    [Theory]
    [InlineData("One study, on semiconductor test planning, found that closed-loop planning cut test cost [1].")]
    [InlineData("The study uses a simulation of chip tests [1].")]
    [InlineData("Its planner uses Bayesian updates [1].")]
    [InlineData("Closed-loop planning reduces the number of tests [1].")]
    [InlineData("The authors report that \"the reviewed frameworks\" is their phrase [1].")]
    public void ASentenceAboutOneStudyIsNotFound(string sentence) => Assert.Null(ReviewWriter.FieldWideSentence(sentence));

    [Theory]
    [InlineData("One study, on semiconductor test planning, found it [1].", true)]
    [InlineData("A single simulation study suggests it [1].", true)]
    [InlineData("The only included study reports it [1].", true)]
    [InlineData("Elhagrasy et al. report it [1].", false)]
    public void SayingThatOneSourceFoundItIsRecognised(string text, bool says) => Assert.Equal(says, ReviewWriter.SaysOneSource(text, WritingProfile.Systematic));

    [Fact]
    public void TheRuleIsOnlyInThePromptWhenEveryThemeRestsOnOneSource()
    {
        Assert.Equal(1, ReviewWriter.OneSourceBehind(OneSource));
        Assert.Null(ReviewWriter.OneSourceBehind(TwoSources));
        Assert.Null(ReviewWriter.OneSourceBehind(Evidence()));
        Assert.Equal("", ReviewWriter.OneSourceRule(TwoSources, WritingProfile.Systematic));
        string rule = ReviewWriter.OneSourceRule(OneSource, WritingProfile.Systematic);
        Assert.Contains("Every theme rests on one study, [1].", rule);
        Assert.Contains("name that study's own setting", rule);
        Assert.Contains("on the evidence of a single study, on <its setting>", rule);
    }

    [Fact]
    public void AnAnswerOnOneSourceMayNotSpeakForTheField()
    {
        var profile = WritingProfile.Systematic;
        // An answer on more than one source is not judged by this rule, so a run with more evidence behaves as before.
        Assert.Null(ReviewWriter.OneSourceAnswerProblem(new[] { "The reviewed frameworks rely on supervisors [1, 2]." }, TwoSources, profile));
        string wide = ReviewWriter.OneSourceAnswerProblem(new[] { "Supervisors restart steps [1, 2].", "Agentic AI frameworks employ closed-loop planning [1]." }, TwoSources, profile)!;
        Assert.StartsWith("answer 2 rests on one study, [1], but \"Agentic AI frameworks employ closed-loop planning [1].\" states its result as true of the field.", wide);
        // With more evidence, an answer on one source need not say so; with one source behind every theme, it must.
        Assert.Null(ReviewWriter.OneSourceAnswerProblem(new[] { "Closed-loop planning cuts test cost [1]." }, TwoSources, profile));
        Assert.StartsWith("answer 1 rests on the one study every theme rests on, [1], but does not say so.",
            ReviewWriter.OneSourceAnswerProblem(new[] { "Closed-loop planning cuts test cost [1]." }, OneSource, profile));
        Assert.Null(ReviewWriter.OneSourceAnswerProblem(new[] { "One study, on semiconductor test planning, found that closed-loop planning cuts test cost [1]." }, OneSource, profile));
        Assert.Null(ReviewWriter.OneSourceAnswerProblem(new[] { ReviewWriter.UnansweredText(profile) }, OneSource, profile));
    }

    [Fact]
    public void OneStudyNamedWithItsOneMarkerIsNotTheReviewsOwnCount()
    {
        Assert.Null(ReviewWriter.OwnCountCited("One study, on semiconductor test planning, found that planning cuts cost [1].", "1 study was included."));
        Assert.NotNull(ReviewWriter.OwnCountCited("One study was included [1, 2].", "1 study was included."));
        Assert.NotNull(ReviewWriter.OwnCountCited("Thirteen studies were included [1].", "13 studies were included."));
    }

    [Fact]
    public void TheConclusionIsCheckedOnlyWhenEveryThemeRestsOnOneSource()
    {
        var profile = WritingProfile.Systematic;
        const string wide = "Agentic AI frameworks employ closed-loop safety planning mechanisms.";
        Assert.Null(ReviewWriter.OneSourceConclusionProblem(wide, TwoSources, profile));
        Assert.Contains($"the conclusion sentence \"{wide}\" states its result as true of the field", ReviewWriter.OneSourceConclusionProblem(wide, OneSource, profile));
        Assert.Contains("but the conclusion does not say so", ReviewWriter.OneSourceConclusionProblem("Closed-loop planning cuts test cost.", OneSource, profile));
        Assert.Null(ReviewWriter.OneSourceConclusionProblem("On the evidence of a single study, on semiconductor test planning, closed-loop planning may cut test cost.", OneSource, profile));
    }

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Adaptive planning",
            Text = "One simulation study, on semiconductor test planning, found that agentic frameworks employ closed-loop planning, which cuts test cost [1]." },
    };

    private static readonly string[] Questions = { "Which safety mechanisms do agentic AI frameworks use?" };
    private const string Wide = "Agentic AI frameworks employ closed-loop planning that cuts test cost [1].";
    private const string Named = "One study, on semiconductor test planning, found that closed-loop planning cuts test cost [1].";
    private const string Discussion = "Closed-loop planning was tested only in simulation, so its cost benefit in practice is unknown [1].";

    private static string Json(string text, string answer) => System.Text.Json.JsonSerializer.Serialize(new { answers = new[] { answer }, text });

    [Fact]
    public async Task AnAnswerOnTheOneStudyIsSentBackUntilItNamesTheStudysSetting()
    {
        var model = new FakeChatService().Returns(Json(Discussion, Wide)).Returns(Json(Discussion, Named));
        var notes = new List<string>();

        var result = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "agentic AI frameworks", "Map safety mechanisms", Sections,
            OneSource, 1, notes.Add, Questions, null);

        Assert.Contains("Every theme rests on one study, [1].", model.Prompts[0]);
        Assert.Contains($"answer 1 rests on one study, [1], but \"{Wide}\" states its result as true of the field.", model.Prompts[1]);
        Assert.Contains(notes, n => n.Contains("an answer that states one source's result as true of the field (1 of 2)"));
        Assert.Equal(Named, Assert.Single(result.Answers!));
    }

    private static string Closing(string conclusion) => System.Text.Json.JsonSerializer.Serialize(new
    {
        limitations = "The evidence rests on one simulation study.",
        implications = "Teams should test closed-loop planning before they rely on it.",
        futureResearchPoints = new[] { new { point = "Trials of closed-loop planning in agentic frameworks should measure test cost.", population = "agentic frameworks", outcome = "test cost" } },
        conclusion,
    });

    [Fact]
    public async Task AConclusionThatSpeaksForTheFieldOnOneStudyIsSentBack()
    {
        const string wide = "Agentic frameworks employ closed-loop planning, which cuts test cost.";
        const string named = "On the evidence of a single simulation study, on semiconductor test planning, closed-loop planning may cut test cost.";
        var model = new FakeChatService().Returns(Closing(wide)).Returns(Closing(named));
        var notes = new List<string>();

        var closing = await ReviewWriter.WriteClosingAsync(model, WritingProfile.Systematic, "agentic AI frameworks", "Map safety mechanisms", "Included: 1.", Sections,
            Discussion, OneSource, 1, notes.Add, Questions, givenAnswers: new[] { Named });

        Assert.Contains("Every theme rests on one study, [1].", model.Prompts[0]);
        Assert.Contains($"the conclusion sentence \"{wide}\" states its result as true of the field", model.Prompts[1]);
        Assert.Contains(notes, n => n.Contains("a result of one source stated as true of the field (1 of 2)"));
        Assert.Equal(named, closing!.Conclusion);
    }

    [Fact]
    public async Task AClosingOnMoreThanOneStudyHasNoOneStudyRule()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing("Closed-loop planning cuts test cost."));
        var closing = await ReviewWriter.WriteClosingAsync(model, WritingProfile.Systematic, "agentic AI frameworks", "Map safety mechanisms", "Included: 2.", Sections,
            Discussion, Evidence(new[] { 1, 2 }), 2, null, Questions, givenAnswers: new[] { Named });

        Assert.DoesNotContain("Every theme rests on one", model.Prompts[0]);
        Assert.Equal("Closed-loop planning cuts test cost.", closing!.Conclusion);
    }
}
