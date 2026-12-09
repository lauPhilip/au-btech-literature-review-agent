using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class ScreeningReviewTests
{
    private static ReviewState StateWith(params ScreeningLog[] logs)
    {
        var state = new ReviewState();
        state.Phases.Screening.AddRange(logs);
        state.Stats.Screened = logs.Length;
        state.Stats.Included = logs.Count(l => l.Decision == "Included");
        state.Stats.Excluded = logs.Count(l => l.Decision == "Excluded" && l.BriefSummary != "N/A");
        state.Stats.FailedPeerReviewCheck = logs.Count(l => l.BriefSummary == "N/A");
        return state;
    }

    private static ScreeningLog Log(string id, string decision, string summary = "summary", string reasoning = "model reasoning") =>
        new(id, $"Title {id}", decision, reasoning, $"Citation {id}", summary);

    [Fact]
    public void OverridesAreRecordedWithTheModelDecisionAndCountersFollow()
    {
        var state = StateWith(Log("a", "Included"), Log("b", "Excluded"), Log("c", "Excluded"));

        PrismaReviewEngine.ApplyScreeningReview(state, new[]
        {
            new ScreeningOverride("a", "Included", null),         // confirmed
            new ScreeningOverride("b", "Included", "Relevant after all"), // changed
        });

        Assert.Equal(2, state.Stats.HumanReviewed);
        Assert.Equal(1, state.Stats.HumanOverrides);
        Assert.Equal(2, state.Stats.Included);
        Assert.Equal(1, state.Stats.Excluded);

        var b = state.Phases.Screening.Single(l => l.PaperId == "b");
        Assert.Equal("Included", b.Decision);
        Assert.Equal("Excluded", b.ModelDecision);
        Assert.True(b.HumanReviewed);
        Assert.Equal("Relevant after all", b.HumanNote);

        var a = state.Phases.Screening.Single(l => l.PaperId == "a");
        Assert.True(a.HumanReviewed);
        Assert.Null(a.ModelDecision);

        var c = state.Phases.Screening.Single(l => l.PaperId == "c");
        Assert.False(c.HumanReviewed);
    }

    [Fact]
    public void IncludingAPeerReviewFilteredRecordMovesItOutOfThatCounter()
    {
        var filtered = Log("p", "Excluded", summary: "N/A",
            reasoning: "Excluded during post-retrieval pre-screening: Document was classified as an un-reviewed preprint.");
        var state = StateWith(filtered);

        PrismaReviewEngine.ApplyScreeningReview(state, new[] { new ScreeningOverride("p", "Included", null) });

        Assert.Equal(0, state.Stats.FailedPeerReviewCheck);
        Assert.Equal(1, state.Stats.Included);
        Assert.Equal(0, state.Stats.Excluded);
        Assert.Contains("human reviewer", state.Phases.Screening[0].BriefSummary);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(10, 10)]
    [InlineData(49, 10)]
    [InlineData(51, 11)]
    [InlineData(100, 20)]
    [InlineData(500, 40)]
    public void TheBlindSampleIsAFifthOfTheRecordsBetweenTenAndForty(int eligible, int size) =>
        Assert.Equal(size, BlindScreeningSample.Size(eligible));

    [Fact]
    public void TheBlindDrawIsRepeatableAndLeavesOutTheRecordsThePeerReviewFilterRemoved()
    {
        var logs = Enumerable.Range(0, 30).Select(i => Log($"r{i}", i % 3 == 0 ? "Included" : "Excluded")).ToList();
        logs.Add(Log("p", "Excluded", summary: "N/A", reasoning: "Excluded during post-retrieval pre-screening: a preprint."));
        var runId = Guid.Parse("0123abcd-0000-0000-0000-000000000000");

        var first = BlindScreeningSample.Draw(runId, logs);
        var again = BlindScreeningSample.Draw(runId, Enumerable.Reverse(logs));

        Assert.Equal("0123abcd", first.Seed);
        Assert.Equal(30, first.Eligible);
        Assert.Equal(10, first.PaperIds.Count);
        Assert.Equal(first.PaperIds, again.PaperIds);
        Assert.DoesNotContain("p", first.PaperIds);
        Assert.Equal(first.PaperIds, logs.Where(BlindScreeningSample.Eligible).Select(l => l.PaperId)
            .OrderBy(id => MultivocalSecondScreening.Rank("0123abcd", id), StringComparer.Ordinal).Take(10));
        var items = BlindScreeningSample.Items(first, logs);
        Assert.Equal(new[] { "PaperId", "Title", "Abstract" }, typeof(BlindSampleItem).GetProperties().Select(p => p.Name));
        Assert.Equal(first.PaperIds, items.Select(i => i.PaperId));
    }

    [Fact]
    public void TheBlindSampleScoresAgreementAndTheSettledDisagreementsMoveTheCounters()
    {
        var state = StateWith(Log("a", "Included"), Log("b", "Excluded"), Log("c", "Excluded"), Log("d", "Included"));
        var sample = new BlindSampleRecord { Seed = "s", Eligible = 4, PaperIds = new() { "a", "b", "c", "d" } };

        BlindScreeningSample.Score(sample, state.Phases.Screening, new[]
        {
            new ScreeningOverride("a", "Included", null),
            new ScreeningOverride("b", "Included", null),
            new ScreeningOverride("c", "Excluded", ExclusionReasons.OffTopic),
            new ScreeningOverride("d", "Excluded", "not a reason key"),
            new ScreeningOverride("x", "Included", null),
        });

        Assert.Equal(4, sample.Rows.Count);
        Assert.Equal(2, sample.Agreed);
        Assert.Equal(0.0, sample.Kappa);
        Assert.Equal(0.0, sample.Pabak);
        Assert.Equal(ExclusionReasons.OffTopic, sample.Rows[2].HumanReason);
        Assert.Equal(ExclusionReasons.Unspecified, sample.Rows[3].HumanReason);
        Assert.Equal(new[] { "b", "d" }, sample.Disagreements.Select(r => r.PaperId));

        BlindScreeningSample.Resolve(state, sample, new[] { new ScreeningOverride("b", "Included", "Fits the criteria") });

        Assert.True(sample.Resolved);
        Assert.Equal(1, BlindScreeningSample.Changed(sample));
        Assert.Equal(BlindScreeningSample.ByPerson, sample.Rows[1].ResolvedBy);
        Assert.Equal(BlindScreeningSample.Kept, sample.Rows[3].ResolvedBy);
        Assert.Equal("Included", sample.Rows[3].Resolution);
        Assert.Equal(3, state.Stats.Included);
        Assert.Equal(1, state.Stats.Excluded);
        var b = state.Phases.Screening.Single(l => l.PaperId == "b");
        Assert.Equal("Excluded", b.ModelDecision);
        Assert.Equal("Fits the criteria", b.HumanNote);
        Assert.Equal(0, state.Stats.HumanReviewed);
    }
}
