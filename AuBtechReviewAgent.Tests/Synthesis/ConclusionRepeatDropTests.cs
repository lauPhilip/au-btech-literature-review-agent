using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #937: in run c65968f9 the closing call's last try failed because conclusion sentence 1 restated the answer to
/// RQ1, and the paper lost its limitations, implications, future research and conclusion. The restating sentence is now
/// sent back once and then dropped in code; when nothing of the conclusion is left, the paper says so.
/// </summary>
public class ConclusionRepeatDropTests
{
    private const string Answer = "Agent loops recover through supervisors that restart failed steps [1, 2].";
    private const string Restated = "Agent loops recover through supervisors that restart failed steps.";
    private const string Reading = "Safe agent loops need recovery first, and certification is still open.";
    private static readonly string[] Questions = { "How do agent loops recover?", "How are agent loops certified?" };
    private static readonly string[] Given = { Answer, ReviewWriter.UnansweredText(WritingProfile.Systematic) };

    // The answers printed as a list before the conclusion, as the multivocal review still prints them (issue #968).
    private static readonly WritingProfile PrintedAnswers = WritingProfile.Systematic with { ConclusionAnswersQuestions = false };

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = "3 studies.",
    };

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Recovery", Text = "Supervisors restart failed agent steps [1, 2]." },
    };

    private static string Closing(string conclusion) => System.Text.Json.JsonSerializer.Serialize(new
    {
        limitations = "The evidence rests on two studies.",
        implications = "Teams should add supervisors.",
        futureResearchPoints = new[] { new { point = "Certification needs its own trials.", population = "certification", outcome = "trials" } },
        conclusion,
    });

    [Fact]
    public void TheRestatingSentenceIsDroppedAndTheReadingKept()
    {
        var notes = new List<string>();

        string kept = ReviewWriter.DropRepeatedAnswers($"{Restated} {Reading}", Given, notes);

        Assert.Equal(Reading, kept);
        string note = Assert.Single(notes);
        Assert.StartsWith("In the conclusion, a sentence that still restated the answer to RQ1 after the last try was dropped in code", note);
        Assert.EndsWith($"\"{Restated}\"", note);
    }

    [Fact]
    public void AConclusionThatOnlyRestatesBecomesTheNoteAndNothingChangesWithoutAnswers()
    {
        var notes = new List<string>();

        Assert.Equal(ReviewWriter.ConclusionRestatedText, ReviewWriter.DropRepeatedAnswers(Restated, Given, notes));
        Assert.Equal(2, notes.Count);
        Assert.Equal(Restated, ReviewWriter.DropRepeatedAnswers(Restated, null, new List<string>()));
        Assert.Null(ReviewWriter.RepeatedAnswerProblem(Reading, Given));
        Assert.StartsWith("conclusion sentence 1 restates the answer to RQ1", ReviewWriter.RepeatedAnswerProblem(Restated, Given));
    }

    [Fact]
    public void TheHardCheckCanBeLeftToTheSoftOne()
    {
        const string known = "3 studies.";
        Assert.Contains("restates the answer to RQ1", ReviewWriter.ClosingProblem("The evidence is thin [1].", "b", "c", Restated, known, 2, givenAnswers: Given));
        Assert.Null(ReviewWriter.ClosingProblem("The evidence is thin [1].", "b", "c", Restated, known, 2, givenAnswers: Given, checkRepeat: false));
    }

    [Fact]
    public async Task TheClosingIsSentBackOnceThenKeptWithoutTheRestatingSentence()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing($"{Restated} {Reading}"));
        var notes = new List<string>();

        var closing = await ReviewWriter.WriteClosingAsync(model, PrintedAnswers, "agent loops", "Map agent loops", "Included: 3.", Sections,
            "Recovery and oversight work together [1, 2].", Evidence(), 3, notes.Add, Questions, new[] { "RQ2" }, Given);

        Assert.NotNull(closing);
        Assert.Equal(Reading, closing!.Conclusion);
        Assert.Equal("The evidence rests on two studies.", closing.EvidenceLimitations);
        Assert.Equal("Teams should add supervisors.", closing.Implications);
        Assert.Single(model.Prompts, p => p.Contains("restates the answer to RQ1"));
        Assert.Contains(notes, n => n.StartsWith("In the conclusion, a sentence that still restated the answer to RQ1"));
    }

    [Fact]
    public async Task WhenNothingOfTheConclusionIsLeftThePaperSaysSoAndKeepsTheOtherParts()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing(Restated));

        var closing = await ReviewWriter.WriteClosingAsync(model, PrintedAnswers, "agent loops", "Map agent loops", "Included: 3.", Sections,
            "Recovery and oversight work together [1, 2].", Evidence(), 3, null, Questions, new[] { "RQ2" }, Given);

        Assert.NotNull(closing);
        Assert.Equal(ReviewWriter.ConclusionRestatedText, closing!.Conclusion);
        Assert.Equal("Certification needs its own trials.", closing.FutureResearch);
    }
}
