using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #949 (run 07eda61c): the language edit split a list sentence, and the abstract said "three patterns may be
/// dominant", named three, and then added the third again as "also dominant". Code counts the items an announced count lists.
/// </summary>
public class AnnouncedCountTests
{
    private const string Before = "The first theme indicates that three patterns may be dominant: layered governance with validation agents, gossip protocols with Byzantine fault tolerance [2], and formal resource preallocation.";
    private const string Run07eda61c = "The first theme indicates that three patterns may be dominant. Layered governance uses validation agents between execution and action. Gossip protocols with Byzantine fault tolerance use cryptographic validation [2]. Formal resource preallocation may also be dominant.";

    [Theory]
    [InlineData(Before, "three patterns", 3, 3)]
    [InlineData(Run07eda61c, "three patterns", 3, 0)]
    [InlineData("Two dominant approaches appear: audit logs and sandboxes.", "two approaches", 2, 2)]
    [InlineData("Four safeguards recur; namely audits; sandboxes; rate limits; and human sign-off [1, 3].", "four safeguards", 4, 4)]
    [InlineData("Three gaps remain: tests (e.g., unit, load) and audits.", "three gaps", 3, 2)]
    [InlineData("Two approaches recur. First, agents audit each other [1]. Second, humans sign off [2].", "two approaches", 2, 2)]
    public void TheItemsOfAnAnnouncedCountAreCounted(string text, string key, int count, int listed)
    {
        var found = Assert.Single(AnnouncedCount.In(text));
        Assert.Equal((key, count, listed), (found.Key, found.Count, found.Listed));
    }

    [Theory]
    [InlineData("Two of the studies report gains [1, 2].")]
    [InlineData("The review included 7 studies in 2 themes.")]
    [InlineData("This process is slow.")]
    public void ATextWithoutACountInWordsAnnouncesNothing(string text) => Assert.Empty(AnnouncedCount.In(text));

    [Fact]
    public void AnEditThatSplitsACountedListIsAProblem()
    {
        Assert.Equal("Rewrite separated a count from the items it counts: \"The first theme indicates that three patterns may be dominant.\" announces three patterns but lists none of them in that sentence, where the text before the edit listed all 3 with it.",
            AnnouncedCount.SplitListProblem(Before, Run07eda61c));
    }

    [Theory]
    // The edit keeps the list with its count, in shorter words.
    [InlineData(Before, "Three patterns may be dominant: layered governance with validation agents, gossip protocols with Byzantine fault tolerance [2], and formal resource preallocation.")]
    // The edit lists the items as First, Second and Third.
    [InlineData(Before, "Three patterns may be dominant. First, layered governance uses validation agents. Second, gossip protocols use Byzantine fault tolerance [2]. Third, formal resource preallocation is used.")]
    // The text before the edit never listed its count, so the edit is not judged on it.
    [InlineData("Three studies report gains [1, 2, 3]. Audits help.", "Three studies report gains [1, 2, 3]. Audits help.")]
    [InlineData(Run07eda61c, Run07eda61c)]
    public void AnEditThatKeepsTheCountWithItsItemsOrHadNoListPasses(string before, string edit) =>
        Assert.Null(AnnouncedCount.SplitListProblem(before, edit));
}
