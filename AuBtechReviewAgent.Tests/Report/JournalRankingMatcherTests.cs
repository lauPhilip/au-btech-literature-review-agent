using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class JournalRankingMatcherTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReturnsNAForBlankJournalName(string journal)
    {
        Assert.Equal("N/A", JournalRankingMatcher.LookupQuartile(journal, 2024));
    }

    [Fact]
    public void ReturnsNAForNullJournalName()
    {
        Assert.Equal("N/A", JournalRankingMatcher.LookupQuartile(null!, 2024));
    }

    [Theory]
    // Razaq 28a57554 (issue #1142): a leading "The" defeated the exact match, and MDPI's Applied Sciences was matched by
    // name to another journal called "Applied Sciences".
    [InlineData("The International Journal of Advanced Manufacturing Technology", null, "Q1")]
    [InlineData("Applied Sciences", "2076-3417", "Q2")]
    [InlineData("Applied Sciences", "14545101", "Q4")]
    [InlineData("Applied Sciences", "9999-9990", "N/A")]
    [InlineData("", "2076-3417", "Q2")]
    public void TheIssnDecidesAndALeadingArticleDoesNotMatter(string journal, string? issn, string quartile) =>
        Assert.Equal(quartile, JournalRankingMatcher.LookupQuartile(journal, 2025, issn == null ? null : new[] { issn }));

    [Fact]
    public void ReturnsNAForUnknownJournal()
    {
        // A name that will not appear in any Scimago dataset, so the lookup falls through to N/A
        // whether or not the ranking CSVs are present in the test run.
        var result = JournalRankingMatcher.LookupQuartile("ZZZ Nonexistent Journal Of Nothing 9999", 2024);

        Assert.Equal("N/A", result);
    }
}
