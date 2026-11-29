using System.Net;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #774: the arXiv search can be limited to subject categories, and the limit is part of the cache key.</summary>
public class ArxivCategorySearchTests
{
    private const string EmptyFeed = """<feed xmlns="http://www.w3.org/2005/Atom"></feed>""";

    private class CapturingHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Yield();
            lock (Urls) Urls.Add(request.RequestUri!.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(EmptyFeed) };
        }
    }

    [Fact]
    public void WithoutCategoriesTheAddressIsUnchanged()
    {
        var source = new ArxivSource();

        Assert.Equal("https://export.arxiv.org/api/query?search_query=all:agentic%20ai&max_results=5", source.QueryUrl("agentic ai", 5));
        Assert.Empty(source.Categories);
        Assert.Equal("", source.SearchScope);
    }

    [Fact]
    public void TheCategoriesLimitTheWholeSearchString()
    {
        var source = new ArxivSource(categories: new[] { "cs.se", "cs.AI" });

        Assert.Equal("https://export.arxiv.org/api/query?search_query=%28all:agentic%20ai%29+AND+%28cat:cs.SE+OR+cat:cs.AI%29&max_results=5",
            source.QueryUrl("agentic ai", 5));
        Assert.Equal(new[] { "cs.SE", "cs.AI" }, source.Categories);
    }

    [Fact]
    public async Task TheSearchSendsTheCategoryClause()
    {
        var handler = new CapturingHandler();
        var source = new ArxivSource(new HttpClient(handler), TimeSpan.Zero, categories: new[] { "cs.SE" });

        await source.FetchPapersAsync("software testing", 3);

        string url = Uri.UnescapeDataString(Assert.Single(handler.Urls));
        Assert.Contains("search_query=(all:software testing)+AND+(cat:cs.SE)&max_results=3", url);
    }

    [Fact]
    public void ACodeOfAnotherShapeNeverReachesTheQuery()
    {
        var source = new ArxivSource(categories: new[] { "cs.SE", "cs.AI)+OR+all:x" });

        Assert.Equal(new[] { "cs.SE" }, source.Categories);
        Assert.DoesNotContain("all:x", source.QueryUrl("q", 5));
    }

    [Fact]
    public void TheScopeNamesTheCategoriesAndIsEmptyForOtherSources()
    {
        IAcademicSource limited = new ArxivSource(categories: new[] { "cs.SE", "cs.AI" });
        IAcademicSource open = new CrossrefSource("test@example.org");

        Assert.Equal("cat:cs.SE+OR+cat:cs.AI", limited.SearchScope);
        Assert.Equal("", open.SearchScope);
    }
}
