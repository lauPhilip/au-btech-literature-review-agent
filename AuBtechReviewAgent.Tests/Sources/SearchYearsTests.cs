using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The run's publication years reach every database in its own query syntax (issue #1114), so a source's cap is not
/// spent on records the year check removes afterwards. Without years each address is the same as before.
/// </summary>
public class SearchYearsTests
{
    private static readonly SearchYears Years = new(2022, 2026);

    public static TheoryData<string, Func<SearchYears, IAcademicSource>, Func<IAcademicSource, string>, string> Sources => new()
    {
        { "OpenAlex", y => new OpenAlexSource("", "", y), s => ((OpenAlexSource)s).QueryUrl("agent loops", 50), "&filter=publication_year:2022-2026" },
        { "Semantic Scholar", y => new SemanticScholarSource("", y), s => ((SemanticScholarSource)s).QueryUrl("agent loops", 50), "&year=2022-2026" },
        { "Crossref", y => new CrossrefSource("", y), s => ((CrossrefSource)s).QueryUrl("agent loops", 50), ",from-pub-date:2022,until-pub-date:2026&select=" },
        { "IEEE Xplore", y => new IeeeXploreSource("test-key", y), s => ((IeeeXploreSource)s).QueryUrl("agent loops", 50), "&start_year=2022&end_year=2026" },
        { "Scopus", y => new ElsevierSource("test-key", y), s => ((ElsevierSource)s).QueryUrl("agent loops", 50), "&date=2022-2027" },
        { "arXiv", y => new ArxivSource(years: y), s => ((ArxivSource)s).QueryUrl("agent loops", 50), "%28all:agent%20loops%29+AND+submittedDate:%5B202201010000+TO+202612312359%5D&max_results=50" },
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public void EverySourceSendsTheYearsInItsOwnSyntaxAndNothingWithoutThem(string name, Func<SearchYears, IAcademicSource> create,
        Func<IAcademicSource, string> address, string filter)
    {
        var limited = create(Years);
        var open = create(default);

        Assert.Contains(filter, address(limited));
        Assert.Equal(address(limited).Replace(filter, name == "Crossref" ? "&select=" : name == "arXiv" ? "all:agent%20loops&max_results=50" : ""), address(open));
        Assert.True(limited.Years.Active);
        string sort = name == "Scopus" ? "sort:relevancy or-blocks" : "";
        Assert.Equal($"{sort} years:2022-2026".Trim(), limited.SearchScope);
        Assert.False(open.Years.Active);
        Assert.Equal(sort, open.SearchScope);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(2022, 0, false)]
    [InlineData(2026, 2022, false)]
    [InlineData(2024, 2024, true)]
    public void ARangeCountsOnlyWithBothYearsInOrder(int from, int to, bool active) =>
        Assert.Equal(active, new SearchYears(from, to).Active);

    [Fact]
    public void ARunGivesItsYearsToEverySourceOfTheCatalogue()
    {
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions());

        foreach (string key in SourceCatalog.AllKeys)
            Assert.Equal(Years, engine.BuiltInSource(key, "test-key", "test-key", "test-key", new[] { "cs.SE" }, Years).Years);
    }

    [Fact]
    public void ArxivKeepsItsCategoriesBesideTheYears()
    {
        var source = new ArxivSource(categories: new[] { "cs.SE" }, years: Years);

        Assert.Equal("cat:cs.SE years:2022-2026", source.SearchScope);
        Assert.Contains("%28%28all:q%29+AND+%28cat:cs.SE%29%29+AND+submittedDate:%5B202201010000+TO+202612312359%5D", source.QueryUrl("q", 5));
    }
}
