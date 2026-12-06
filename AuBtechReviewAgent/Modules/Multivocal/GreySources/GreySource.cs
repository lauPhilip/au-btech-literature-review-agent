using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// One grey literature source found by a search (a Q&A post, a repository, an article, a report), and the free searches
// that find them (decision 1 in docs/roadmap/mlr-todo.md). What a source says is fetched and checked later; the record
// holds what the search returned, so the selection step can screen it. Its id is prefixed by the source
// ("stackexchange:123"), its address is always http(s) (rule 7), its kind is a key of MultivocalGuidelines.GreyTypes,
// and its date is when it was published or created, for a code repository its creation date, never its last push, which
// is kept as its update (#249; null for older runs). Its signals are the counts the source reports (score, views,
// stars) for the quality checklist's impact item.
//
// Each search has the key the plan uses (MultivocalGuidelines.GreySearches) and keeps the raw answers of its last
// search, so the run can save them exactly as received, as for the academic databases. The shared helpers give one HTTP
// client that decompresses answers, since Stack Exchange always compresses them (the academic client does not need to),
// and turn HTML from an API into one line of plain text, cut to a length that is enough for screening: inline
// formatting disappears without a gap ("<i>summaries</i>."), block elements leave a space.
public sealed record GreyRecord(
    string Id,
    string Title,
    string Summary,
    string Url,
    string Producer,
    string Site,
    string Kind,
    DateTime? Published,
    IReadOnlyDictionary<string, long> Signals,
    DateTime? Updated = null);

public interface IGreySource
{
    string Key { get; }

    string Name { get; }

    Task<List<GreyRecord>> SearchAsync(string query, int maxResults);

    IReadOnlyList<string> LastRawResponses { get; }
}

public static class GreySourceHttp
{
    public static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(OpenSourceHttp.UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public static Task<string> GetAsync(string url, IDictionary<string, string>? headers = null) =>
        OpenSourceHttp.GetStringAsync(url, headers, client: Client);

    public static string PlainText(string? html, int maxLength = 1500)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        string text = Regex.Replace(html, @"<(script|style)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</?(a|b|i|em|strong|code|span|sub|sup|small|mark)(\s[^>]*)?>", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", " ");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd() + "…";
    }

    public static string WebAddress(string? url) => AuBtechReviewAgent.WebAddress.IsHttp(url) ? url!.Trim() : "";

    public static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : "";

    public static IReadOnlyDictionary<string, long> Signals(params (string Name, long? Value)[] values) =>
        values.Where(v => v.Value is not null).ToDictionary(v => v.Name, v => v.Value!.Value);
}
