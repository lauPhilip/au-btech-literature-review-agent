using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The Boolean string Scopus is sent (issue #1203): words the search string coordinates with "and" or "or" form one OR
/// block when both are acronyms or each stands alone, so a string about two related tools no longer needs a paper to name
/// both, while words of longer terms ("language models and knowledge graphs") stay joined with AND like every other word,
/// and the operator words never reach Scopus as words (issue #1122).
/// </summary>
public class ScopusQueryTests
{
    [Theory]
    [InlineData("agent loops", "agent AND loops")]
    [InlineData("artificial intelligence in SIEM and SOAR for security operations centers",
        "artificial AND intelligence AND in AND (SIEM OR SOAR) AND for AND security AND operations AND centers")]
    [InlineData("alert triage in SIEM, SOAR and SOC platforms", "alert AND triage AND in AND (SIEM OR SOAR OR SOC) AND platforms")]
    [InlineData("faults OR failures in diagnosis not Medical", "(faults OR failures) AND in AND diagnosis AND Medical")]
    [InlineData("large language models and knowledge graphs", "large AND language AND models AND knowledge AND graphs")]
    [InlineData("logs, alerts and traces in SOCs", "(logs OR alerts OR traces) AND in AND SOCs")]
    [InlineData("LLMs and GNNs for scheduling", "(LLMs OR GNNs) AND for AND scheduling")]
    [InlineData("and digital twins or", "digital AND twins")]
    [InlineData("logs, alerts", "logs AND alerts")]
    [InlineData("android notation", "android AND notation")]
    public void WordsJoinedByAndOrOrBecomeOneBlock(string query, string sent) =>
        Assert.Equal(sent, ScopusQuery.Build(query));

    [Fact]
    public void NotEndsABlockAndIsLeftOut() =>
        Assert.Equal("intrusion AND detection AND medical", ScopusQuery.Build("intrusion and not detection medical"));
}
