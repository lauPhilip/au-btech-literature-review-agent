using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Behaviour that a mutation run on Verification (issue #625, docs/mutation-testing.md) showed no test held:
/// each test here fails when the matching surviving mutant is put back into the code.
/// </summary>
public class CitationCheckGapTests
{
    private const string Text = "LLMoxie separates inference, governance and application layers for scale. It was tested on two sites only.";

    private static ReferencedPaper Paper() =>
        new(1, "paper1", "Paper 1", "An abstract about agents.", new List<DocumentChunk> { new("paper1", 1, Text) });

    private static string Answer(string verdict, string quote) =>
        $$"""{"results":[{"sentence":1,"verdict":"{{verdict}}","excerpt":"E2","quote":"{{quote}}","reason":"r"}]}""";

    private static async Task<CitationSupportResult> CheckTwiceAsync(string first, string second)
    {
        var chat = new FakeChatService().Returns(first).Returns(second);
        var cited = CitationSupportChecker.ExtractCitedSentences("LLMoxie separates inference from governance at scale [1].", "discussion");
        return Assert.Single(await CitationSupportChecker.CheckAsync(chat, cited, new[] { Paper() }, secondCheck: true));
    }

    [Fact]
    public async Task ASecondCheckThatIsWorseNeverReplacesTheFirstVerdict()
    {
        var r = await CheckTwiceAsync(
            Answer("partially_supported", "separates inference, governance and application layers"),
            Answer("not_supported", "It was tested on two sites only"));

        Assert.Equal(CitationSupportChecker.Partial, r.Verdict);
        Assert.Equal(CitationSupportChecker.NotSupported, r.SecondVerdict);
        Assert.Equal("first check", r.ResolvedBy);
    }

    [Fact]
    public async Task ASecondCheckOfTheSameRankKeepsTheFirstQuote()
    {
        var r = await CheckTwiceAsync(
            Answer("partially_supported", "separates inference, governance and application layers"),
            Answer("partially_supported", "It was tested on two sites only"));

        Assert.Equal("separates inference, governance and application layers", r.Quote);
        Assert.Equal("first check", r.ResolvedBy);
    }

    [Fact]
    public async Task AVerdictWordTheCheckDoesNotKnowCountsAsUnverifiable()
    {
        var chat = new FakeChatService().Returns(Answer("strongly_supported", "separates inference, governance and application layers"));
        var cited = CitationSupportChecker.ExtractCitedSentences("LLMoxie separates inference from governance [1].", "discussion");

        var r = Assert.Single(await CitationSupportChecker.CheckAsync(chat, cited, new[] { Paper() }));

        Assert.Equal(CitationSupportChecker.Unverifiable, r.Verdict);
    }

    [Fact]
    public async Task TheCitationCheckPromptSaysThePaperTextIsData()
    {
        var chat = new FakeChatService().Returns(Answer("not_supported", ""));
        var cited = CitationSupportChecker.ExtractCitedSentences("LLMoxie separates inference from governance [1].", "discussion");

        await CitationSupportChecker.CheckAsync(chat, cited, new[] { Paper() });

        Assert.Contains(PromptSafety.DataOnlyNotice, Assert.Single(chat.Prompts));
    }

    [Theory]
    [InlineData("Model said 'supported' but its quote could not be found in E2.", "full text", true)]
    [InlineData("Model said 'supported' but its quote could not be found in E1.", "none", false)]
    [InlineData("The model gave no verdict for this sentence.", "full text", false)]
    public void AQuoteThatWasNotFoundIsRepairedOnlyWhenThereIsTextToRepairFrom(string reason, string basis, bool needsRepair) =>
        Assert.Equal(needsRepair, CitationRepairer.NeedsRepair(
            new CitationSupportResult { Verdict = CitationSupportChecker.Unverifiable, Reason = reason, EvidenceBasis = basis }));

    [Theory]
    [InlineData("[2] shows that loops recover [1].", true)]  // the kept [2] carries the sentence's subject
    [InlineData("[1, 2] show that loops recover.", true)]     // [2] stays in the shared marker
    public void AMarkerThatKeepsAReferenceIsNotJudgedAsDropped(string sentence, bool canDrop) =>
        Assert.Equal(canDrop, CitationRepairer.CanDrop(sentence, new[] { 1 }));

    // #782: a marker at the end of a clause still stands where a noun goes when the word before it needs one.
    [Theory]
    [InlineData("The gap is widest in [1].", false)]           // would leave "widest in."
    [InlineData("It differs between [2] and [1].", false)]     // would leave "between [2] and."
    [InlineData("This was shown by [1], not by surveys.", false)]
    [InlineData("Loops recover [1].", true)]                   // a content word before it: "Loops recover."
    [InlineData("Loops recover [1]; they also fail [2].", true)]
    [InlineData("It was studied by [1] [2].", true)]           // [2] stays and takes the place after "by"
    public void AMarkerAfterAWordThatNeedsANounIsNotDroppedAtAClauseEnd(string sentence, bool canDrop) =>
        Assert.Equal(canDrop, CitationRepairer.CanDrop(sentence, new[] { 1 }));

    // #1194: a dropped marker takes with it the clause only it backed; when that clause cannot be cut, nothing is dropped.
    [Theory]
    [InlineData("Agents use proximal policy optimization [2], or a hybrid of policy optimization and ant colony search in air traffic systems [1].", "Agents use proximal policy optimization [2].")]
    [InlineData("Loops recover from faults [1], and agents log calls [2].", "Agents log calls [2].")]
    [InlineData("Loops recover from faults in production [1] and agents log calls [2].", null)]
    [InlineData("Loops recover [1], as audits show [2].", "Loops recover, as audits show [2].")]
    [InlineData("Loops recover from faults [1, 2].", "Loops recover from faults [2].")]
    [InlineData("Loops recover from faults [1].", "Loops recover from faults.")]
    public void ADroppedCitationTakesTheClauseItAloneBacked(string sentence, string? after) =>
        Assert.Equal(after, CitationRepairer.DropCitations(sentence, new[] { 1 }));

    // #1148: a drop that reads well but would change what the sentence says is not made.
    [Theory]
    [InlineData("Sewage treatment, job shop scheduling and robot job shops are reported [1], [2] and [3] respectively.", new[] { 1 }, "respectively")]
    [InlineData("Some studies relied on controlled experiments [1, 2].", new[] { 1 }, "several sources")]
    [InlineData("Studies report lower latency with caching [1], [2].", new[] { 2 }, "several sources")]
    [InlineData("Several studies relied on controlled experiments [1], [2], [3].", new[] { 1 }, null)]
    [InlineData("Loops recover from faults [1, 2].", new[] { 1 }, null)]
    [InlineData("One study, of the \"many studies\" named, tested loops [1, 2].", new[] { 1 }, null)]
    public void ADropThatWouldPairAListWronglyOrLeaveAPluralOnOneSourceIsNotMade(string sentence, int[] drop, string? why)
    {
        string? breaks = CitationRepairer.DropBreaks(sentence, drop);
        if (why == null) Assert.Null(breaks);
        else Assert.Contains(why, breaks);
    }

    [Fact]
    public void TwoDroppedMarkersInARowAfterByAreNotDropped() =>
        Assert.False(CitationRepairer.CanDrop("It was studied by [1] [2].", new[] { 1, 2 }));
}
