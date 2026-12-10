using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The two databases that need a key, Scopus (ElsevierSource) and IEEE Xplore, tested on stored answers in the documented
/// formats: their raw answers are kept like every other database's (issue #469), and Scopus's first author, author list
/// and year are read as a reference needs them (issue #470). A Scopus search is sorted by relevance (issue #1121), leaves
/// out the words Scopus reads as operators (issue #1122) and asks for at most 25 records a request (issue #1123).
/// </summary>
public class KeyedSourceTests
{
    private static readonly DateTime SearchDay = new(2026, 11, 23);

    [Fact]
    public void EveryAcademicSourceKeepsItsRawAnswers()
    {
        var sources = typeof(IAcademicSource).Assembly.GetTypes()
            .Where(t => typeof(IAcademicSource).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            .ToList();

        Assert.Contains(typeof(ElsevierSource), sources);
        Assert.Contains(typeof(IeeeXploreSource), sources);
        // The interface's default is an empty list: a source that does not declare its own saves nothing.
        var missing = sources.Where(t => t.GetProperty(nameof(IAcademicSource.LastRawResponses), BindingFlags.Public | BindingFlags.Instance) == null)
            .Select(t => t.Name).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void ScopusStandardViewGivesTheFirstAuthorAndMarksTheListAsPartial()
    {
        const string json = """
        {"search-results":{"opensearch:totalResults":"2","entry":[
          {"dc:identifier":"SCOPUS_ID:105055666438","dc:title":"SMARF: A semantic memory compression framework","dc:creator":"Liu J.",
           "prism:publicationName":"Reliability Engineering and System Safety","prism:coverDate":"2027-03-01",
           "prism:coverDisplayDate":"March 2027","prism:doi":"10.1016/j.ress.2026.113770","subtypeDescription":"Article"},
          {"dc:identifier":"SCOPUS_ID:2","dc:title":"Older work","dc:creator":"Ab C.","prism:coverDate":"2024-05-01","dc:description":"  A real abstract.  ",
           "author":[{"authname":"Ab C.","surname":"Ab","given-name":"Carla"},{"authname":"De F.","surname":"De","given-name":"Finn"}]}
        ]}}
        """;
        var papers = ElsevierSource.Parse(json, SearchDay);

        Assert.Equal(new[] { "Liu J.", ApaCitationBuilder.EtAl }, papers[0].Authors);
        Assert.Equal("Published: 2026", papers[0].PublishedDate);
        Assert.Equal("Liu, J., et al. (2026). SMARF: A semantic memory compression framework. *Reliability Engineering and System Safety*. https://doi.org/10.1016/j.ress.2026.113770",
            ApaCitationBuilder.Build(papers[0]).Citation);
        Assert.Equal(new[] { "Ab, Carla", "De, Finn" }, papers[1].Authors);
        Assert.Equal("Published: 2024", papers[1].PublishedDate);
        Assert.Equal("", papers[0].Abstract);
        Assert.Equal("A real abstract.", papers[1].Abstract);
    }

    [Theory]
    [InlineData("2025-06-01", "10.1016/j.ress.2025.1", "2025")]
    [InlineData("2027-03-01", "10.1016/j.ress.2026.113770", "2026")]
    [InlineData("2027-03-01", "10.1109/ACCESS.2026.1", "in press")]
    [InlineData("2027-03-01", "10.1016/j.ress.2027.1", "in press")]
    [InlineData("2027", null, "2027")]
    [InlineData("", null, "N/A")]
    public void AnIssueDatedAfterTheSearchIsCitedByItsOnlineYear(string coverDate, string? doi, string expected) =>
        Assert.Equal(expected, ElsevierSource.Year(coverDate, doi, SearchDay));

    [Fact]
    public void AnArticleInPressWithoutAnOnlineYearIsCitedWithoutAYear()
    {
        var paper = new AcademicPaper("SCOPUS_ID:3", "In press", "", $"Published: {ElsevierSource.Year("2027-01-01", null, SearchDay)}", new() { "Ab C." }, "Journal");

        Assert.Contains("(n.d.)", ApaCitationBuilder.Build(paper).Citation);
    }

    [Theory]
    [InlineData("agent loops", "ALL(agent%20AND%20loops)")]
    [InlineData("large language models and knowledge graphs", "ALL(large%20AND%20language%20AND%20models%20AND%20knowledge%20AND%20graphs)")]
    [InlineData("faults failures diagnosis not Medical", "ALL(faults%20AND%20failures%20AND%20diagnosis%20AND%20Medical)")]
    [InlineData("android notation", "ALL(android%20AND%20notation)")]
    [InlineData("AI in SIEM and SOAR", "ALL(AI%20AND%20in%20AND%20%28SIEM%20OR%20SOAR%29)")]
    [InlineData("(\"knowledge graph\" OR ontology) AND diagnosis", "TITLE-ABS-KEY%28%28%22knowledge%20graph%22%20OR%20ontology%29%20AND%20diagnosis%29")]
    [InlineData("(\"knowledge graph\" OR ontology AND diagnosis", "ALL(knowledge%20AND%20graph%20AND%20ontology%20AND%20diagnosis)")]
    public void AScopusSearchLeavesOutOperatorWordsAndIsSortedByRelevance(string query, string sent) =>
        Assert.Equal($"https://api.elsevier.com/content/search/scopus?query={sent}&count=10&view=STANDARD&sort=relevancy",
            new ElsevierSource("test-key").QueryUrl(query, 10));

    private class ScopusPages(int available, int failFrom = int.MaxValue) : HttpMessageHandler
    {
        public List<string> Asked { get; } = new();
        public List<string?> Keys { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Yield();
            string address = request.RequestUri!.Query;
            int count = int.Parse(Regex.Match(address, @"[?&]count=(\d+)").Groups[1].Value);
            var offset = Regex.Match(address, @"[?&]start=(\d+)");
            int start = offset.Success ? int.Parse(offset.Groups[1].Value) : 0;
            Asked.Add($"{count}/{start}");
            Keys.Add(request.Headers.TryGetValues("X-ELS-APIKey", out var key) ? key.Single() : null);
            if (count > ElsevierSource.PageSize || start >= failFrom)
                return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("Exceeds the maximum number allowed for the service level") };
            var rows = Enumerable.Range(start, Math.Max(0, Math.Min(count, available - start)))
                .Select(i => $$"""{"dc:identifier":"SCOPUS_ID:{{i}}","dc:title":"Paper {{i}}","prism:coverDate":"2024-05-01"}""").ToList();
            if (rows.Count == 0) rows.Add("""{"@_fa":"true","error":"Result set was empty"}""");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"search-results\":{\"link\":\"?apiKey=test-key\",\"entry\":[" + string.Join(",", rows) + "]}}"),
            };
        }
    }

    [Theory]
    [InlineData(10, 100, "10/0", 10)]
    [InlineData(50, 100, "25/0 25/25", 50)]
    [InlineData(31, 100, "25/0 6/25", 31)]
    [InlineData(50, 30, "25/0 25/25", 30)]
    [InlineData(50, 25, "25/0 25/25", 25)]
    [InlineData(50, 7, "25/0", 7)]
    public async Task ScopusIsAskedForAtMost25RecordsARequestAndTheRestPageByPage(int wanted, int available, string asked, int found)
    {
        var pages = new ScopusPages(available);
        var source = new ElsevierSource("test-key", client: new HttpClient(pages));

        var papers = await source.FetchPapersAsync("agent loops", wanted);

        Assert.Equal(asked, string.Join(" ", pages.Asked));
        Assert.Equal(Enumerable.Range(0, found).Select(i => $"SCOPUS_ID:{i}"), papers.Select(p => p.Id));
        Assert.All(pages.Keys, key => Assert.Equal("test-key", key));
        Assert.Equal(pages.Asked.Count, source.LastRawResponses.Count);
        Assert.All(source.LastRawResponses, raw => Assert.Contains("[key removed]", raw));
        Assert.All(source.LastRawResponses, raw => Assert.DoesNotContain("test-key", raw));
    }

    [Fact]
    public async Task AScopusPageThatIsRefusedFailsTheWholeSearchAndKeepsNoAnswer()
    {
        var source = new ElsevierSource("test-key", client: new HttpClient(new ScopusPages(100, failFrom: 25)));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => source.FetchPapersAsync("agent loops", 50));

        Assert.Contains("Code 400", error.Message);
        Assert.Empty(source.LastRawResponses);
    }

    [Fact]
    public void IeeeXploreAnswersAreParsedWithEveryAuthor()
    {
        const string json = """
        {"total_records":1,"articles":[{"article_number":"10123456","title":"Agents in practice","abstract":"We study agents.",
          "publication_title":"IEEE Access","publication_year":2025,"doi":"10.1109/ACCESS.2025.1",
          "authors":{"authors":[{"full_name":"Jane Doe"},{"full_name":"Kim Lee"}]}}]}
        """;
        var paper = Assert.Single(IeeeXploreSource.Parse(json));

        Assert.Equal("IEEE_10123456", paper.Id);
        Assert.Equal(new[] { "Jane Doe", "Kim Lee" }, paper.Authors);
        Assert.Equal("Published: 2025", paper.PublishedDate);
    }
}
