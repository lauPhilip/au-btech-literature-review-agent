using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Issue #1360: in Razaq run 275c4fc9 the repair removed the first sentence of the answer to RQ1, which then opened "It
// was also associated ..."; the sense check called it readable. Code now finds a sentence that points back to a removed
// one, and has the paragraph rewritten, or leaves the sentence out when the rewrite is kept back.
public class RepairDanglingTests
{
    private const string Field = "researchAnswer1";
    private const string First = "The integration of LLMs and KGs was associated with superior diagnostic accuracy compared to conventional approaches [1, 10, 15].";
    private const string FirstNarrowed = "The integration of LLMs and KGs was associated with superior diagnostic accuracy compared to conventional approaches [1].";
    private const string Second = "It was also associated with interpretable reasoning through structured knowledge and attention mechanisms [3, 6] and efficient online deployment [3, 5].";
    private const string SecondNow = "It was also associated with interpretable reasoning through structured knowledge [3, 6] and efficient online deployment [3].";
    private const string Third = "Robustness to data scarcity was achieved through knowledge-driven architectures [7, 22].";

    private static readonly CitationRepair[] RunRepairs =
    {
        new(Field, First, FirstNarrowed, "drop_citation", new[] { 10, 15 }, "", ""),
        new(Field, Second, SecondNow, "rewrite", new[] { 3, 5 }, "", ""),
        new(Field, FirstNarrowed, "", "delete", new[] { 1 }, "", "", 2),
    };

    [Theory]
    [InlineData("It was also associated with X [3].", true)]
    [InlineData("These methods cut faults [3].", true)]
    [InlineData("However, costs rose [3].", true)]
    [InlineData("Costs were also lower [3].", true)]
    [InlineData("This review found little evidence.", false)]
    [InlineData("Robustness was achieved [7].", false)]
    [InlineData("Italian plants report fewer faults [7].", false)]
    public void ASentenceThatPointsBackIsKnownByItsOpening(string sentence, bool pointsBack) =>
        Assert.Equal(pointsBack, RepairSense.OpensPointingBack(sentence));

    [Fact]
    public void TheRunsAnswerOpensOnASentenceWhoseNeighbourWasRemoved()
    {
        string before = $"{First} {Second} {Third}";
        Assert.Equal(SecondNow, RepairSense.DanglingSentence($"{SecondNow} {Third}", before, Field, RunRepairs));
        // Without a removal, or when the model wrote the sentence first, it is left to the sense check.
        Assert.Null(RepairSense.DanglingSentence($"{SecondNow} {Third}", before, Field, RunRepairs.Take(2).ToList()));
        Assert.Null(RepairSense.DanglingSentence($"{SecondNow} {Third}", $"{Second} {First} {Third}", Field, RunRepairs));
    }

    [Fact]
    public async Task WhenTheRewriteIsKeptBackTheDanglingSentenceIsLeftOutAndTheLogSaysSo()
    {
        var model = new FakeChatService().RespondsWith(p => p.Contains("so that it reads well again") ? """{"text":"Accuracy rose [9]."}""" : throw new InvalidOperationException("unexpected call"));
        var checks = new[] { (SecondNow, 3, 0), (SecondNow, 6, 0), (Third, 7, 1), (Third, 22, 1) }
            .Select(c => new CitationSupportResult { Field = Field, Sentence = c.Item1, Reference = c.Item2, SentenceIndex = c.Item3, Verdict = CitationSupportChecker.Supported }).ToList();

        var (fields, kept, log) = await RepairSense.CheckAsync(model, new() { (Field, $"{First} {Second} {Third}") }, new() { (Field, $"{SecondNow} {Third}") },
            checks, RunRepairs, Array.Empty<ReferencedPaper>(), new Dictionary<int, IReadOnlyList<string>>(), new GroundingOptions(Parallelism: 1, SecondCheck: false));

        Assert.Equal(Third, Assert.Single(fields).Text);
        var entry = Assert.Single(log);
        Assert.Equal(RepairSense.DanglingLeftOut, entry.Outcome);
        Assert.Contains("points back to a sentence the repair removed", entry.Note);
        Assert.Equal(new[] { (7, 0), (22, 0) }, kept.Select(c => (c.Reference, c.SentenceIndex)));
        Assert.DoesNotContain(model.Prompts, p => p.Contains("Judge only whether the paragraph still reads well"));
    }
}
