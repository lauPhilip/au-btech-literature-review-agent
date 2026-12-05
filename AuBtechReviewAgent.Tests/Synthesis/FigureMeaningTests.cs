using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1009, run f1029d7e: the abstract and the answer to RQ2 gave "consensus performance at an 85.7% fault rate", where
/// 85.7% is the share of faulty nodes the consensus withstood, and the answer said "practice-based reports describe
/// real-world deployment" for one source.
/// </summary>
public class FigureMeaningTests
{
    private const string RunAbstract = "Controlled experiments showed consensus performance at an 85.7% fault rate.";
    private const string RunAnswer = "Evaluation measured productivity gains of 38% [4], consensus performance at an 85.7% fault rate [5], and an accuracy of 90.47% [6], while practice-based reports describe real-world deployment [7].";

    [Fact]
    public void TheRunsAbstractSentenceIsSentBack()
    {
        Assert.Equal(RunAbstract.TrimEnd('.'), ReviewWriter.ConditionOnlyClause(RunAbstract));
        Assert.StartsWith("in the abstract, \"Controlled experiments showed consensus performance at an 85.7% fault rate\" gives a figure that names a condition",
            ReviewWriter.ConditionFigureProblem(RunAbstract, "the abstract"));
    }

    [Fact]
    public void TheRunsAnswerIsSentBackForItsConditionClauseFirst()
    {
        Assert.Equal("consensus performance at an 85.7% fault rate", ReviewWriter.ConditionOnlyClause(RunAnswer));
        Assert.StartsWith("in answer 2, \"consensus performance at an 85.7% fault rate\"",
            ReviewWriter.AnswerFigureProblem(new[] { "Supervisors restart failed steps [1].", RunAnswer }, WritingProfile.Systematic));
    }

    [Theory]
    [InlineData("The consensus withstood a fault rate of 85.7% [5].")]
    [InlineData("The protocol kept 90% accuracy at a 30% fault rate [5].")]
    [InlineData("Throughput fell by 12% under a 30\\% load [2].")]
    [InlineData("Productivity rose by 38% [4].")]
    [InlineData("Agents ran at a steady pace [3].")]
    public void AFigureThatSaysWhatWasMeasuredPasses(string text) => Assert.Null(ReviewWriter.ConditionOnlyClause(text));

    [Fact]
    public void ThePluralForOneSourceIsFound()
    {
        Assert.Equal("while practice-based reports describe real-world deployment [7]", ReviewWriter.PluralForOneSource(RunAnswer));
        Assert.StartsWith("in answer 1, \"while practice-based reports describe real-world deployment [7]\" speaks of several studies but cites one",
            ReviewWriter.PluralOneSourceProblem(RunAnswer.Replace(" at an 85.7% fault rate", ""), "answer 1", WritingProfile.Systematic));
    }

    [Theory]
    [InlineData("Practice reports describe real-world deployment [3, 7].")]
    [InlineData("A review of 25 studies reports gains in test coverage [2].")]
    [InlineData("Two reports describe deployment in plants [7].")]
    [InlineData("One of the reports describes deployment [7].")]
    [InlineData("One practice report describes real-world deployment [7].")]
    public void ACountedPluralOrOneNamedSourcePasses(string text) => Assert.Null(ReviewWriter.PluralForOneSource(text));

    [Fact]
    public void ThePluralIsReadOnlyInTheClauseItsMarkerCloses()
    {
        Assert.Equal("and studies of plants measure uptime [8]", ReviewWriter.PluralForOneSource("Reports describe deployment [3, 7], and studies of plants measure uptime [8]."));
    }

    [Fact]
    public async Task TheDiscussionCallSendsAnAnswerBackOnceForAPluralForOneSource()
    {
        var evidence = new ReviewEvidence
        {
            Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
            BaseFacts = "3 studies.",
        };
        var sections = new List<SynthesisSection> { new() { Field = "synthesis-1", ThemeId = "T1", Heading = "Recovery", Text = "Supervisors restart failed agent steps [1, 2]." } };
        string Json(string answer) => System.Text.Json.JsonSerializer.Serialize(new { answers = new[] { answer }, text = "Recovery and oversight work together [1, 2]." });
        const string Plural = "Reports describe supervisors that restart failed agent steps [1].";
        const string One = "One study describes supervisors that restart failed agent steps [1].";
        var model = new FakeChatService().Returns(Json(Plural)).Returns(Json(One));
        var notes = new List<string>();

        var result = await ReviewWriter.WriteDiscussionAndAnswersAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", sections, evidence, 3,
            notes.Add, new[] { "How do agent loops recover?" }, null);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("speaks of several studies but cites one", model.Prompts[1]);
        Assert.Equal(One, result.Answers!.Single());
        Assert.Contains(notes, n => n.StartsWith("The discussion call was sent back for a figure without what it measures, or a plural for one source"));
    }
}
