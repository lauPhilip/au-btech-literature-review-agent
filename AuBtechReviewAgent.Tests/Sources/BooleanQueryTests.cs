using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Concept-block search strings (issue #1027): a string with brackets, quotes or capital AND/OR is parsed into blocks of
/// synonyms, refused when it breaks the rules, and written in each database's own syntax; a plain string is not Boolean.
/// </summary>
public class BooleanQueryTests
{
    private const string Razaq = "(\"knowledge graph\" OR ontolog* OR LLM OR BERT) AND (\"fault diagnosis\" OR troubleshooting)";

    [Theory]
    [InlineData(Razaq, "TITLE-ABS-KEY((\"knowledge graph\" OR ontolog* OR LLM OR BERT) AND (\"fault diagnosis\" OR troubleshooting))",
        "(\"knowledge graph\" OR ontolog* OR LLM OR BERT) AND (\"fault diagnosis\" OR troubleshooting)",
        "(\"knowledge graph\" OR ontolog OR LLM OR BERT) AND (\"fault diagnosis\" OR troubleshooting)",
        "(all:\"knowledge graph\" OR all:ontolog OR all:LLM OR all:BERT) AND (all:\"fault diagnosis\" OR all:troubleshooting)",
        "knowledge graph fault diagnosis")]
    [InlineData("\"electric tractor\" AND (cost* OR adoption OR \"willingness to pay\")",
        "TITLE-ABS-KEY(\"electric tractor\" AND (cost* OR adoption OR \"willingness to pay\"))",
        "\"electric tractor\" AND (cost* OR adoption OR \"willingness to pay\")",
        "\"electric tractor\" AND (cost OR adoption OR \"willingness to pay\")",
        "all:\"electric tractor\" AND (all:cost OR all:adoption OR all:\"willingness to pay\")",
        "electric tractor cost")]
    [InlineData("(SIEM OR SOAR)  AND  \"alert   triage\"", "TITLE-ABS-KEY((SIEM OR SOAR) AND \"alert triage\")",
        "(SIEM OR SOAR) AND \"alert triage\"", "(SIEM OR SOAR) AND \"alert triage\"",
        "(all:SIEM OR all:SOAR) AND all:\"alert triage\"", "SIEM alert triage")]
    public void WritesEachDatabaseItsOwnString(string query, string scopus, string ieee, string openAlex, string arxiv, string plain)
    {
        var parsed = BooleanQuery.TryParse(query);
        Assert.NotNull(parsed);
        Assert.Equal(scopus, parsed!.ForScopus());
        Assert.Equal(ieee, parsed.ForIeee());
        Assert.Equal(openAlex, parsed.ForOpenAlex());
        Assert.Equal(arxiv, parsed.ForArxiv());
        Assert.Equal(plain, parsed.Plain());
    }

    [Theory]
    [InlineData("large language models and knowledge graphs for fault diagnosis")]
    [InlineData("SIEM and SOAR or SOC")]
    public void APlainStringIsNotBoolean(string query)
    {
        Assert.False(BooleanQuery.LooksBoolean(query));
        Assert.Null(BooleanQuery.TryParse(query));
    }

    [Theory]
    [InlineData("(a OR b AND c", "terms inside brackets must be joined with OR")]
    [InlineData("(a OR b) c", "concepts must be joined with AND")]
    [InlineData("(a OR b) NOT c", "concepts must be joined with AND")]
    [InlineData("(\"open quote OR b)", "a quote is not closed")]
    [InlineData("(ab* OR b) AND c", "each term must be a word")]
    [InlineData("(\"digital twin*\" OR b) AND c", "each term must be a word")]
    [InlineData("a AND b AND c AND d AND e", "at most 4 concepts")]
    [InlineData("() AND c", "each term must be a word")]
    [InlineData("(a OR b) AND", "each term must be a word")]
    public void ABrokenStringIsRefusedWithItsReason(string query, string reason)
    {
        Assert.True(BooleanQuery.LooksBoolean(query));
        Assert.Contains(reason, BooleanQuery.Parse(query, out var parsed));
        Assert.Null(parsed);
    }
}
