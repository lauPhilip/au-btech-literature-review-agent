using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Match counts before a run (issue #1385): each search string is counted once in each database a start would search,
// the total comes from the database's own answer, a failed or silent database is shown as not counted, and a string is
// flagged only when every database that answered found next to nothing. The warning is written in code.
public class SearchHitsTests
{
    internal sealed class CountingSource(Func<string, int?> total, bool fails = false) : IAcademicSource
    {
        private string _last = "";
        public List<(string Query, int Size)> Calls { get; } = new();
        public string SourceName => "Fake";
        public IReadOnlyList<string> LastRawResponses => total(_last) is { } n ? new[] { "{\"meta\":{\"count\":" + n + "}}" } : new[] { "{\"results\":[]}" };
        public Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
        {
            lock (Calls) Calls.Add((query, maxResults));
            _last = query;
            if (fails) throw new HttpRequestException("503 Service Unavailable");
            return Task.FromResult(new List<AcademicPaper>());
        }
    }

    private static SourceHits Hits(int? total) => new("openalex", "OpenAlex", total);

    [Theory]
    [InlineData(new[] { 0, 3 }, true)]
    [InlineData(new[] { 10, -1 }, true)]
    [InlineData(new[] { 0, 11 }, false)]
    [InlineData(new[] { -1, -1 }, false)]
    public void A_string_is_near_zero_only_when_every_database_that_answered_found_next_to_nothing(int[] totals, bool nearZero) =>
        Assert.Equal(nearZero, SearchHits.IsNearZero(totals.Select(t => Hits(t < 0 ? null : t)).ToList()));

    [Theory]
    [InlineData(new[] { false, false }, null)]
    [InlineData(new[] { true }, "Your search string finds next to nothing")]
    [InlineData(new[] { true, true }, "Every search string finds next to nothing")]
    [InlineData(new[] { false, true }, "The search string \"s1\" finds next to nothing")]
    [InlineData(new[] { true, false, true }, "2 of your 3 search strings find next to nothing")]
    public void The_warning_names_the_strings_that_find_next_to_nothing(bool[] low, string? opening)
    {
        var strings = low.Select((l, i) => new StringHits("s" + i, new[] { Hits(l ? 0 : 500) }, l)).ToList();
        string? warning = SearchHits.Warning(strings);
        if (opening == null) Assert.Null(warning);
        else Assert.StartsWith(opening, warning);
    }

    [Fact]
    public async Task Every_string_is_counted_once_in_every_database_with_a_page_of_one_and_failures_are_not_guessed()
    {
        var open = new CountingSource(q => q.Contains("team") ? 4200 : 2);
        var broken = new CountingSource(_ => 0, fails: true);
        var silent = new CountingSource(_ => null);
        var check = await SearchHits.CountAsync(new (string, IAcademicSource)[] { ("openalex", open), ("crossref", broken), ("arxiv", silent) },
            new[] { "domain knowledge difference", " team cognition ", "Domain knowledge difference" }, default);

        Assert.Equal(new[] { "domain knowledge difference", "team cognition" }, check.Strings.Select(s => s.SearchString));
        Assert.All(open.Calls, c => Assert.Equal(1, c.Size));
        Assert.Equal(2, open.Calls.Count);
        var first = check.Strings[0].Databases;
        Assert.Equal(new SourceHits("openalex", "OpenAlex", 2), first[0]);
        Assert.Equal("Crossref", first[1].Source);
        Assert.Null(first[1].Total);
        Assert.Contains("not counted: 503", first[1].Error);
        Assert.Equal("not counted: the database gave no total", first[2].Error);
        Assert.True(check.Strings[0].NearZero);
        Assert.False(check.Strings[1].NearZero);
        Assert.StartsWith("The search string \"domain knowledge difference\" finds next to nothing", check.Warning);
    }

    [Fact]
    public async Task The_engine_counts_the_query_and_the_approved_strings_in_the_databases_a_start_would_search()
    {
        var made = new List<string>();
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            SourceFactory = key => { lock (made) made.Add(key); return new CountingSource(_ => 7); },
        };
        var request = new ReviewRequest("shared mental models", "o", "i", "e", 5, SelectedSources: new[] { "openalex", "scopus", "arxiv" },
            SearchStrings: new[] { "transactive memory" });
        var check = await engine.CountSearchHitsAsync(request);

        Assert.Equal(new[] { "arxiv", "openalex" }, made.Order());
        Assert.Equal(new[] { "shared mental models", "transactive memory" }, check.Strings.Select(s => s.SearchString));
        Assert.All(check.Strings, s => Assert.Equal(new[] { 7, 7 }, s.Databases.Select(d => d.Total!.Value)));
        Assert.StartsWith("Every search string finds next to nothing", check.Warning);
    }
}
