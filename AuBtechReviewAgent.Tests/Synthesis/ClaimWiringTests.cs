using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #847 in the writing steps: a theme, the discussion with its answers and the conclusion are sent back once for a claim too strong for their certainty or design, then kept with a note.</summary>
public class ClaimWiringTests
{
    private static ReviewEvidence Evidence(string level = "low", bool surveys = true) => new()
    {
        Sources = new[]
        {
            new EvidenceSource { Reference = 1, ReferenceLine = "Author 1 (2025).", CannotShowCause = surveys },
            new EvidenceSource { Reference = 2, ReferenceLine = "Author 2 (2025).", CannotShowCause = surveys },
        },
        Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Logs", Sources = new[] { 1, 2 } } },
        BaseFacts = "2 studies.",
        AnswerCertainty = new[] { new AnswerCertainty("RQ1", level) },
    };

    private static readonly List<SynthesisSection> Sections = new() { new SynthesisSection { Field = "synthesis-1", Heading = "Logs", Text = "Logging helps recovery [1, 2]." } };

    [Fact]
    public async Task AThemeThatClaimsCauseFromSurveysIsSentBackOnceThenKeptWithANote()
    {
        const string Cause = "Logging leads to faster recovery [1, 2].", Fixed = "Logging was associated with faster recovery [1, 2].";
        var evidence = Evidence();
        var sentBack = new FakeChatService().Returns($$"""{"heading":"Logs","text":"{{Cause}}"}""").Returns($$"""{"heading":"Logs","text":"{{Fixed}}"}""");
        var (fixedSection, fixedCoverage) = await ReviewWriter.WriteThemeAsync(sentBack, WritingProfile.Systematic, "goal", evidence, evidence.Themes[0], 1, referenceCount: 2);

        Assert.Contains("cross-sectional, qualitative, descriptive or case-study design", sentBack.Prompts[0]);
        Assert.Contains("says \"leads to\", but it cites only cross-sectional", sentBack.Prompts[1]);
        Assert.Equal(Fixed, fixedSection!.Text);
        Assert.DoesNotContain(fixedCoverage.WritingNotes!, n => n.Contains("kept although"));

        var kept = new FakeChatService().Returns($$"""{"heading":"Logs","text":"{{Cause}}"}""").Returns($$"""{"heading":"Logs","text":"{{Cause}}"}""");
        var (keptSection, keptCoverage) = await ReviewWriter.WriteThemeAsync(kept, WritingProfile.Systematic, "goal", evidence, evidence.Themes[0], 1, referenceCount: 2);

        Assert.Equal(2, kept.Prompts.Count);
        Assert.Equal(Cause, keptSection!.Text);
        Assert.Contains(keptCoverage.WritingNotes!, n => n.StartsWith("The subsection was kept although a sentence still states cause from designs that cannot show it"));
    }

    [Fact]
    public async Task AThemeOnDesignsThatCanShowCauseOrWithoutDesignsIsNeverSentBack()
    {
        const string Cause = "Logging leads to faster recovery [1, 2].";
        foreach (var evidence in new[] { Evidence(surveys: false), new ReviewEvidence { Sources = Evidence().Sources.Select(s => new EvidenceSource { Reference = s.Reference, ReferenceLine = s.ReferenceLine }).ToList(), Themes = Evidence().Themes } })
        {
            var model = new FakeChatService().Returns($$"""{"heading":"Logs","text":"{{Cause}}"}""");
            var (section, _) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "goal", evidence, evidence.Themes[0], 1, referenceCount: 2);

            Assert.Single(model.Prompts);
            Assert.Equal(evidence.DesignsKnown, model.Prompts[0].Contains("cross-sectional, qualitative, descriptive or case-study design"));
            Assert.Equal(Cause, section!.Text);
        }
    }

    [Fact]
    public async Task AnAnswerThatShowsMoreThanItsCertaintyAllowsIsSentBackOnceThenKeptWithANote()
    {
        const string Strong = """{"answers":["Studies show faster recovery [1, 2]."],"text":"Recovery and audits complement each other [1, 2]."}""";
        const string Hedged = """{"answers":["Studies suggest faster recovery [1, 2]."],"text":"Recovery and audits complement each other [1, 2]."}""";
        var evidence = Evidence();
        var notes = new List<string>();

        var sentBack = new FakeChatService().Returns(Strong).Returns(Hedged);
        var fixedAnswers = await ReviewWriter.WriteDiscussionAndAnswersAsync(sentBack, WritingProfile.Systematic, "logs", "goal", Sections, evidence, 2, notes.Add, new[] { "How do agents recover?" }, null);

        Assert.Contains("CERTAINTY OF THE EVIDENCE BEHIND EACH ANSWER", sentBack.Prompts[0]);
        Assert.Contains("RQ1: low", sentBack.Prompts[0]);
        Assert.Contains("answer to RQ1: \"Studies show faster recovery [1, 2].\" says \"show\"", sentBack.Prompts[1]);
        Assert.Equal("Studies suggest faster recovery [1, 2].", Assert.Single(fixedAnswers.Answers!));
        Assert.DoesNotContain(notes, n => n.Contains("kept although"));

        var kept = new FakeChatService().Returns(Strong).Returns(Strong);
        var keptAnswers = await ReviewWriter.WriteDiscussionAndAnswersAsync(kept, WritingProfile.Systematic, "logs", "goal", Sections, evidence, 2, notes.Add, new[] { "How do agents recover?" }, null);

        Assert.Equal("Studies show faster recovery [1, 2].", Assert.Single(keptAnswers.Answers!));
        Assert.Contains(notes, n => n.StartsWith("The answers were kept although one still claims more than its certainty allows"));
    }

    [Fact]
    public async Task AnAnswerRatedHighMayShowAndNoCertaintyBlockIsSentWithoutRatings()
    {
        const string Strong = """{"answers":["Studies show faster recovery [1, 2]."],"text":"Recovery and audits complement each other [1, 2]."}""";
        var model = new FakeChatService().Returns(Strong);

        var answers = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "logs", "goal", Sections, Evidence("high"), 2, null, new[] { "How do agents recover?" }, null);

        Assert.Single(model.Prompts);
        Assert.Equal("Studies show faster recovery [1, 2].", Assert.Single(answers.Answers!));

        var unrated = new FakeChatService().Returns(Strong);
        var plain = new ReviewEvidence { Sources = Evidence().Sources, Themes = Evidence().Themes, BaseFacts = "2 studies." };
        await ReviewWriter.WriteDiscussionAndAnswersAsync(unrated, WritingProfile.Systematic, "logs", "goal", Sections, plain, 2, null, new[] { "How do agents recover?" }, null);
        Assert.DoesNotContain("CERTAINTY OF THE EVIDENCE", unrated.Prompts[0]);
        Assert.DoesNotContain("Code sends back a sentence that does", unrated.Prompts[0]);
    }

    private const string Closing = """{"limitations":"The evidence rests on abstracts only [1].","implications":"Teams should add logs [1].","futureResearchPoints":[{"point":"Replay needs study [2].","population":"replay","outcome":"study"}],"conclusion":"{0}"}""";

    [Fact]
    public async Task AConclusionThatShowsMoreThanTheWeakestAnswerAllowsIsSentBackOnceThenKeptWithANote()
    {
        var evidence = Evidence();
        var certainty = new[] { new AnswerCertainty("RQ1", "moderate"), new AnswerCertainty("RQ2", "very low") };
        var notes = new List<string>();
        string Reply(string conclusion) => Closing.Replace("{0}", conclusion);

        var sentBack = new FakeChatService().Returns(Reply("Logging causes faster recovery.")).Returns(Reply("Logging may help recovery."));
        var closing = await ReviewWriter.WriteClosingAsync(sentBack, WritingProfile.Systematic, "logs", "goal", "2 studies.", Sections, "Logs help [1, 2].", evidence, 2, notes.Add, certainty: certainty);

        Assert.Contains("uses none of \"show\"", sentBack.Prompts[0]);
        Assert.Contains("the conclusion: \"Logging causes faster recovery.\" says \"causes\", but the evidence behind it is rated very low certainty", sentBack.Prompts[1]);
        Assert.Equal("Logging may help recovery.", closing!.Conclusion);
        Assert.DoesNotContain(notes, n => n.Contains("kept although"));

        var kept = new FakeChatService().Returns(Reply("Logging causes faster recovery.")).Returns(Reply("Logging causes faster recovery."));
        var keptClosing = await ReviewWriter.WriteClosingAsync(kept, WritingProfile.Systematic, "logs", "goal", "2 studies.", Sections, "Logs help [1, 2].", evidence, 2, notes.Add, certainty: certainty);

        Assert.Equal("Logging causes faster recovery.", keptClosing!.Conclusion);
        Assert.Contains(notes, n => n.StartsWith("The conclusion was kept although it still claims more than its certainty allows"));
    }
}
