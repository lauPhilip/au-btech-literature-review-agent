using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1338 (run eba2ba51): "the search strings added 87, 83, 87, 87 records not found by an earlier string" had no
/// "and", and counted the first string as adding to earlier ones.
/// </summary>
public class SearchYieldTextTests
{
    [Fact]
    public void Run_eba2ba51sFourStringsGetAFirstClauseAndANaturalList() =>
        Assert.Equal("The first search string found 87 records, and the next ones, in the order they were run, added 83, 87, and 87 not found by an earlier string",
            SearchYieldText.Sentence(new[] { 87, 83, 87, 87 }));

    [Fact]
    public void TwoAndThreeStringsReadNaturally()
    {
        Assert.Equal("The first search string found 10 records, and the second added 0 not found by the first", SearchYieldText.Sentence(new[] { 10, 0 }));
        Assert.Equal("The first search string found 1 record, and the next ones, in the order they were run, added 1 and 1 not found by an earlier string",
            SearchYieldText.Sentence(new[] { 1, 1, 1 }));
    }

    [Fact]
    public void NoStringsGiveNoSentence() => Assert.Equal("", SearchYieldText.Sentence(System.Array.Empty<int>()));
}
