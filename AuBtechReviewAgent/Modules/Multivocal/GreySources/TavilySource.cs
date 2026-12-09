using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Web pages found by the Tavily search API, for the lean grey literature review (docs/roadmap/grey-review.md, decision
// 0024). Tavily's API agreement forbids storing its output, so this search keeps none of it: in place of the raw answer
// it keeps a note written in code with the search string, when it ran, Tavily's request id and the address of each hit
// in Tavily's order (Kept). The title and snippet in the records live only in memory, for screening; the run must not
// write them to a file, and what a page says comes from the run's own snapshot of it. Lau chose this on 9 December 2026
// over a search engine whose terms allow keeping results.
//
// One request is sent per search string with search_depth "basic" (one credit), at most MaxResults hits, no answer and
// no page text. The plan's dates and sites go in start_date, end_date, include_domains and exclude_domains. The key goes
// in the Authorization header and is never in the body, the note or an error. A result's kind is read from its address
// in code (KindOf), since a web page says nothing else about what it is.
public sealed class TavilySource : IGreySource
{
    private const string Api = "https://api.tavily.com/search";
    public const int MaxResults = 20;

    private readonly string _apiKey;
    private readonly WebSearchFilter _filter;
    private readonly Func<string, string, Task<string>> _post;
    private readonly List<string> _kept = new();

    public TavilySource(string apiKey, WebSearchFilter? filter = null, Func<string, string, Task<string>>? post = null)
    {
        _apiKey = apiKey;
        _filter = filter ?? WebSearchFilter.None;
        _post = post ?? PostAsync;
    }

    public string Key => "tavily";
    public string Name => "Tavily web search";
    public IReadOnlyList<string> LastRawResponses => _kept;

    public static string RequestBody(string query, int maxResults, WebSearchFilter filter)
    {
        var body = new Dictionary<string, object>
        {
            ["query"] = query.Trim(),
            ["search_depth"] = "basic",
            ["max_results"] = Math.Clamp(maxResults, 1, MaxResults),
            ["include_answer"] = false,
            ["include_raw_content"] = false,
        };
        if (filter.Since is { } since) body["start_date"] = since.ToString("yyyy-MM-dd");
        if (filter.Before is { } before) body["end_date"] = before.ToString("yyyy-MM-dd");
        if (filter.CleanSites.Count > 0) body["include_domains"] = filter.CleanSites;
        if (filter.CleanExcludedSites.Count > 0) body["exclude_domains"] = filter.CleanExcludedSites;
        return JsonSerializer.Serialize(body);
    }

    public async Task<List<GreyRecord>> SearchAsync(string query, int maxResults)
    {
        _kept.Clear();
        string json = await _post(_apiKey, RequestBody(query, maxResults, _filter));
        var records = Parse(json).Take(Math.Clamp(maxResults, 1, MaxResults)).ToList();
        _kept.Add(Kept(query, RequestIdOf(json), records, DateTime.UtcNow));
        return records;
    }

    public static string Kept(string query, string requestId, IReadOnlyList<GreyRecord> records, DateTime searched) =>
        JsonSerializer.Serialize(new
        {
            search = "tavily",
            note = "Tavily's terms forbid keeping its answer; only the addresses of its hits are kept.",
            query = query.Trim(),
            searched = searched.ToString("o"),
            request_id = requestId,
            addresses = records.Select(r => r.Url).ToList(),
        });

    public static string RequestIdOf(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return GreyJson.Str(doc.RootElement, "request_id");
    }

    public static List<GreyRecord> Parse(string json)
    {
        var records = new List<GreyRecord>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array) return records;
        foreach (var hit in results.EnumerateArray())
        {
            string url = GreySourceHttp.WebAddress(GreyJson.Str(hit, "url"));
            string title = GreySourceHttp.PlainText(GreyJson.Str(hit, "title"), 300);
            if (url.Length == 0 || title.Length == 0 || records.Any(r => r.Url == url)) continue;
            records.Add(new GreyRecord(
                $"tavily:{url}",
                title,
                GreySourceHttp.PlainText(GreyJson.Str(hit, "content")),
                url,
                "",
                GreySourceHttp.HostOf(url),
                KindOf(url),
                DateTime.TryParse(GreyJson.Str(hit, "published_date"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null,
                GreySourceHttp.Signals()));
        }
        return records;
    }

    public static string KindOf(string url)
    {
        string host = GreySourceHttp.HostOf(url);
        string path = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath.ToLowerInvariant() : "";
        bool On(params string[] sites) => sites.Any(s => host == s || host.EndsWith("." + s));
        if (On("github.com", "gitlab.com", "bitbucket.org")) return "code";
        if (On("stackoverflow.com", "stackexchange.com", "serverfault.com", "superuser.com", "askubuntu.com", "reddit.com", "news.ycombinator.com", "quora.com")) return "qa";
        if (path.EndsWith(".pdf")) return "white-papers";
        if (host.StartsWith("docs.") || host.StartsWith("developer.") || host.StartsWith("learn.") || On("readthedocs.io", "readthedocs.org")
            || path.StartsWith("/docs/") || path.StartsWith("/documentation/")) return "documentation";
        if (host.StartsWith("news.") || On("bbc.co.uk", "theguardian.com", "nytimes.com", "reuters.com", "theverge.com", "wired.com", "techcrunch.com", "zdnet.com", "infoq.com")) return "news";
        return "blogs";
    }

    private static async Task<string> PostAsync(string apiKey, string body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Api) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var response = await GreySourceHttp.Client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"api.tavily.com answered {(int)response.StatusCode} {response.ReasonPhrase}", null, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}
