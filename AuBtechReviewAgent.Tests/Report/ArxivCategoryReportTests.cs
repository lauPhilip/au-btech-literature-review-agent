using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #774: an arXiv category limit is in the protocol and in the note under the search strategy table; issue #789:
/// and in the methods text (PRISMA item 6).
/// </summary>
public class ArxivCategoryReportTests
{
    private static List<PlatformSearchLog> Logs() => new()
    {
        new() { SourceName = "arXiv API", QueryUsed = "agent loops", Timestamp = "2026-11-20 10:00:00 UTC", PapersFound = 5, Status = "Completed Successfully" },
        new() { SourceName = "Crossref", QueryUsed = "agent loops", Timestamp = "2026-11-20 10:00:09 UTC", PapersFound = 2, Status = "Completed Successfully" },
    };

    private static ReviewRequest Request(params string[] categories) =>
        new("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 5,
            SelectedSources: new[] { "arxiv", "crossref" }, ArxivCategories: categories);

    [Fact]
    public void TheProtocolNamesTheCategories()
    {
        string protocol = ProtocolWriter.Write(Guid.NewGuid(), Request("cs.SE", "cs.AI"), new[] { "arXiv", "Crossref" }, "m", new RunsOptions(), DateTime.UtcNow);

        Assert.Contains("- arXiv is searched only in the subject categories cs.SE or cs.AI (cat: in its query); the other sources are not limited by subject.", protocol);
    }

    [Fact]
    public void TheProtocolSaysNothingWithoutCategoriesOrWithoutArxiv()
    {
        string none = ProtocolWriter.Write(Guid.NewGuid(), Request(), new[] { "arXiv", "Crossref" }, "m", new RunsOptions(), DateTime.UtcNow);
        string noArxiv = ProtocolWriter.Write(Guid.NewGuid(), Request("cs.SE"), new[] { "Crossref" }, "m", new RunsOptions(), DateTime.UtcNow);

        Assert.DoesNotContain("subject categories", none);
        Assert.DoesNotContain("subject categories", noArxiv);
    }

    [Fact]
    public void TheNoteSaysArxivWasLimitedAndTheOtherSourcesAsBefore()
    {
        string note = SearchStrategyTable.Note(Logs(), maxResultsPerSource: 5, searchStrings: 1, arxivCategories: new[] { "cs.SE" });

        Assert.Contains("arXiv searched all fields for the string, only in the subject categories cs.SE (search_query=all: AND cat:). ", note);
        Assert.Contains(SearchStrategyTable.HowSent["Crossref"], note);
    }

    [Fact]
    public void WithoutCategoriesTheNoteIsUnchanged()
    {
        string before = SearchStrategyTable.Note(Logs(), maxResultsPerSource: 5, searchStrings: 1);
        string empty = SearchStrategyTable.Note(Logs(), maxResultsPerSource: 5, searchStrings: 1, arxivCategories: Array.Empty<string>());

        Assert.Equal(before, empty);
        Assert.Contains(SearchStrategyTable.HowSent["arXiv API"] + ". ", before);
    }

    [Fact]
    public void TheTableCarriesTheLimitInItsNote()
    {
        string tex = SearchStrategyTable.Latex(Logs(), "tab:A.4", PaperLatex.Escape, 5, 1, arxivCategories: new[] { "cs.SE", "cs.AI" });

        Assert.Contains("only in the subject categories cs.SE or cs.AI", tex);
    }

    [Fact]
    public void TheMethodsTextNamesTheCategories()
    {
        var date = new DateTime(2026, 11, 20);
        string two = MethodsSectionWriter.InformationSources(new[] { "arXiv", "Crossref" }, Array.Empty<string>(), Logs(), date, arxivCategories: new[] { "cs.SE", "cs.AI" });
        string one = MethodsSectionWriter.InformationSources(new[] { "arXiv", "Crossref" }, Array.Empty<string>(), Logs(), date, arxivCategories: new[] { "cs.SE" });

        Assert.Contains("searched on 2026-11-20 (UTC): arXiv and Crossref. The arXiv search was limited to the subject categories cs.SE or cs.AI; the other sources were not limited by subject. ", two);
        Assert.Contains("The arXiv search was limited to the subject category cs.SE; the other sources", one);
    }

    [Fact]
    public void WithoutCategoriesTheMethodsTextIsUnchanged()
    {
        var date = new DateTime(2026, 11, 20);
        string before = MethodsSectionWriter.InformationSources(new[] { "arXiv", "Crossref" }, Array.Empty<string>(), Logs(), date);
        string empty = MethodsSectionWriter.InformationSources(new[] { "arXiv", "Crossref" }, Array.Empty<string>(), Logs(), date, arxivCategories: Array.Empty<string>());

        Assert.Equal(before, empty);
        Assert.DoesNotContain("subject categor", before);
    }
}
