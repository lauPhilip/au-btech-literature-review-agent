using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// The total matches each database names in its own answer (issue #1027), read the same way from a saved answer.
public class SearchTotalsTests
{
    [Theory]
    [InlineData("""{"meta":{"count":12034,"per_page":25},"results":[]}""", 12034)]
    [InlineData("""{"search-results":{"opensearch:totalResults":"871","entry":[]}}""", 871)]
    [InlineData("""{"total_records":56,"articles":[]}""", 56)]
    [InlineData("""{"status":"ok","message":{"total-results":3310,"items":[]}}""", 3310)]
    [InlineData("""{"total":402,"offset":0,"data":[]}""", 402)]
    [InlineData("""<?xml version="1.0"?><feed xmlns:opensearch="http://a9.com/-/spec/opensearch/1.1/"><opensearch:totalResults xmlns:opensearch="http://a9.com/-/spec/opensearch/1.1/">219</opensearch:totalResults></feed>""", 219)]
    [InlineData("""{"results":[]}""", null)]
    [InlineData("""{"meta":{"count":"many"}}""", null)]
    [InlineData("""{"total":-3}""", null)]
    [InlineData("""[1,2]""", null)]
    [InlineData("not json", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TheTotalIsReadFromEachDatabasesOwnField(string? raw, int? expected) =>
        Assert.Equal(expected, SearchTotals.From(raw));
}
