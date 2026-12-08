using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #984: a lead-in before a colon that joins several sources under one claim is judged against each of them,
/// not only against the first.
/// </summary>
public class JoiningClaimTests
{
    private const string Run63e454a5 = "Human oversight is applied selectively rather than uniformly, with intervention scaled to risk: "
        + "a risk-proportionate human-in-the-loop gate triggers only for high-risk changes [12], and HIL-integrated agentic test "
        + "pipelines exhibit 15–25 percentage point better fault coverage [7].";

    [Fact]
    public void TheSecondSourceIsJudgedInTheFrameTheLeadInSets()
    {
        Assert.Equal("Human oversight is applied selectively rather than uniformly, with intervention scaled to risk: "
            + "HIL-integrated agentic test pipelines exhibit 15–25 percentage point better fault coverage",
            CitationSupportChecker.AttributedClause(Run63e454a5, 7));
        // The first source's clause starts at the sentence's start, so it holds the lead-in once already.
        Assert.StartsWith("Human oversight is applied selectively", CitationSupportChecker.AttributedClause(Run63e454a5, 12));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(CitationSupportChecker.AttributedClause(Run63e454a5, 12), "Human oversight"));
    }

    [Theory]
    [InlineData("Three recovery patterns recur across frameworks: retries [1], fallback models [2] and audits [3].", 2,
        "Three recovery patterns recur across frameworks: fallback models")]
    [InlineData("Agent frameworks handle faults in two ways — supervisors restart failed steps [1], and checkpoints restore state [2].", 2,
        "Agent frameworks handle faults in two ways: checkpoints restore state")]
    public void AListOrADashLeadInFramesEachLaterSource(string sentence, int reference, string expected) =>
        Assert.Equal(expected, CitationSupportChecker.AttributedClause(sentence, reference));

    // #1148: each citation of a "respectively" list is judged on its own item.
    [Theory]
    [InlineData("Municipal sewage treatment, flexible job shop scheduling, and job shops with robots are reported [1], [2] and [3] respectively.", 2,
        "flexible job shop scheduling (the item of the list \"Municipal sewage treatment, flexible job shop scheduling, and job shops with robots are reported\" that this paper is cited for, respectively)")]
    [InlineData("Municipal sewage treatment and job shops with robots are reported [1] [3], respectively.", 1,
        "Municipal sewage treatment (the item of the list \"Municipal sewage treatment and job shops with robots are reported\" that this paper is cited for, respectively)")]
    [InlineData("Sewage treatment, scheduling and robots are reported [1], [2] respectively.", 2, "Sewage treatment, scheduling and robots are reported")] // three items, two markers
    public void EachCitationOfARespectivelyListIsJudgedOnItsItem(string sentence, int reference, string expected) =>
        Assert.Equal(expected, CitationSupportChecker.AttributedClause(sentence, reference));

    [Theory]
    [InlineData("Loops recover from faults [1] and agents log many calls [2].", 2, "agents log many calls")] // no lead-in
    [InlineData("In short: loops recover [1], and agents log many calls [2].", 2, "agents log many calls")] // lead-in under four words
    [InlineData("Supervisors restart failed steps [1]: checkpoints then restore the state [2].", 2, "checkpoints then restore the state")] // the colon comes after a marker
    public void ASentenceWithoutALeadInIsJudgedAsBefore(string sentence, int reference, string expected) =>
        Assert.Equal(expected, CitationSupportChecker.AttributedClause(sentence, reference));

    [Fact]
    public void ATimeOrARatioIsNotALeadIn()
    {
        Assert.Null(CitationSupportChecker.LeadIn("Runs at 10:30 were faster for all agent frameworks [1]", 52));
        Assert.Null(CitationSupportChecker.LeadIn("A 3:1 ratio of retries held across the frameworks [1]", 50));
    }

    [Fact]
    public async Task ThePromptGivesTheFramedClauseAndTheRuleForIt()
    {
        var chat = new FakeChatService().Returns("""{"results":[{"sentence":1,"verdict":"not_supported","reason":"HIL is hardware-in-the-loop here"}]}""");
        var cited = CitationSupportChecker.ExtractCitedSentences(Run63e454a5, "synthesis-1").Select(s => s with { References = new[] { 7 } }).ToList();
        var paper = new ReferencedPaper(7, "P7", "Agentic validation of automotive software", "HIL-integrated agentic test pipelines exhibit 15-25 percentage point better fault coverage.",
            new List<DocumentChunk>());
        var results = await CitationSupportChecker.CheckAsync(chat, cited, new[] { paper });

        Assert.Contains("Attributed to [7]: \"Human oversight is applied selectively rather than uniformly, with intervention scaled to risk: HIL-integrated", chat.Prompts[0]);
        Assert.Contains("must support its element as a case of that lead-in", chat.Prompts[0]);
        Assert.Equal(CitationSupportChecker.NotSupported, Assert.Single(results).Verdict);
        Assert.Equal("citation-check-v3", CitationSupportChecker.CheckPromptVersion); // cached verdicts of earlier prompts are not reused
    }
}
