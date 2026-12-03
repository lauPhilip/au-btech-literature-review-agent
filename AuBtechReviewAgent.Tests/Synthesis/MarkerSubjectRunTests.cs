using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #950, run 07eda61c: the answers are written by the discussion call, which now sends back an answer or a paragraph
/// whose subject is a bare marker ("[2] demonstrates"), and tells it to name the run's earlier reviews as reviews.
/// </summary>
public class MarkerSubjectRunTests
{
    private static ReviewEvidence Evidence(bool withReview = true) => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = "3 studies.",
        SecondaryStudies = withReview ? new Dictionary<int, string> { [3] = "systematic review" } : new Dictionary<int, string>(),
    };

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Recovery", Text = "Supervisors restart failed agent steps [1, 2]." },
    };

    private static readonly string[] Questions = { "How do agent loops recover?" };

    private const string Discussion = "Recovery and oversight work together [1, 2].";
    private const string Answer = "Agent loops recover through supervisors that restart failed steps [1, 2].";
    private const string Fragment = "Agent loops recover through supervisors [1]; [2] demonstrates restarts of failed steps.";

    private static string Json(string text, string answer) => System.Text.Json.JsonSerializer.Serialize(new { answers = new[] { answer }, text });

    [Fact]
    public async Task AnAnswerWithAMarkerAsItsSubjectIsSentBackAndTheReviewIsNamedInThePrompt()
    {
        var model = new FakeChatService().Returns(Json(Discussion, Fragment)).Returns(Json(Discussion, Answer));
        var notes = new List<string>();

        var result = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", Sections,
            Evidence(), 3, notes.Add, Questions, null);

        Assert.Contains("In the answers, name [3] (systematic review) as a review", model.Prompts[0]);
        Assert.Contains("Never make a marker the subject of a sentence or clause", model.Prompts[0]);
        Assert.Contains("answer 1: \"" + Fragment + "\" makes the marker its subject (\"[2] demonstrates\")", model.Prompts[1]);
        Assert.Contains(notes, n => n.Contains("a citation used as a sentence's subject (1 of 2)"));
        Assert.Equal(Answer, Assert.Single(result.Answers!));
    }

    [Fact]
    public async Task AMarkerLeftAsTheSubjectAfterTheSendBacksIsKeptWithANote()
    {
        var model = new FakeChatService().RespondsWith(_ => Json("Recovery works [1]. [2] shows that oversight needs humans.", Answer));
        var notes = new List<string>();

        var result = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", Sections,
            Evidence(withReview: false), 3, notes.Add, Questions, null);

        Assert.DoesNotContain("In the answers, name", model.Prompts[0]);
        Assert.Contains("the discussion: \"[2] shows that oversight needs humans.\" makes the marker its subject", model.Prompts[1]);
        Assert.Contains(notes, n => n.Contains("was kept") && n.Contains("with a citation used as a sentence's subject"));
        Assert.Contains("[2] shows that oversight needs humans.", result.Text);
        Assert.Equal(Answer, Assert.Single(result.Answers!));
    }

    private static string Closing(string answer) => System.Text.Json.JsonSerializer.Serialize(new
    {
        limitations = "The evidence rests on two studies.",
        implications = "Teams should add supervisors.",
        futureResearchPoints = new[] { new { point = "Certification needs its own trials.", population = "certification", outcome = "trials" } },
        conclusion = "Safe agent loops need recovery first.",
        answers = new[] { answer },
    });

    [Fact]
    public async Task TheClosingCallSendsBackItsOwnAnswerWithAMarkerAsItsSubject()
    {
        var model = new FakeChatService().Returns(Closing(Fragment)).Returns(Closing(Answer));
        var notes = new List<string>();

        var closing = await ReviewWriter.WriteClosingAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", "Included: 3.", Sections,
            Discussion, Evidence(), 3, notes.Add, Questions);

        Assert.NotNull(closing);
        Assert.Contains("In the answers, name [3] (systematic review) as a review", model.Prompts[0]);
        Assert.Contains("answer 1: \"" + Fragment + "\" makes the marker its subject (\"[2] demonstrates\")", model.Prompts[1]);
        Assert.Equal(Answer, Assert.Single(closing!.Answers!));
    }
}
