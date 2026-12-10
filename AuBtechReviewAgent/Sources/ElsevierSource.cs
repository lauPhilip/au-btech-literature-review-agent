using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Scopus and ScienceDirect through the Elsevier API, with the user's own key (BYOK).
// One HttpClient serves the whole app, since a new one per run exhausts sockets under load; the key differs per user, so
// it is sent per request in a header. The raw answer is kept for the run with its SHA-256 (issue #469), and any copy of
// the key is removed from it, as no key may reach a run's files.
// The STANDARD view gives only the first author (dc:creator, as "Liu J."), so such a list ends with
// ApaCitationBuilder.EtAl; the COMPLETE view's author list is used whole when present (issue #470). Error rows are skipped.
// The year cited: prism:coverDate is the issue date, which for an article in press can lie after the search; such an
// article is cited by the year it went online, which an Elsevier DOI carries ("10.1016/j.ress.2026.113770"), or as
// "in press" without one (issue #470). The run's years go in the date parameter, which reads the issue date, so the last
// year asked for is one later than the run's and the year check after the search decides (issue #1114).
// Three rules of the Scopus search keep a search from being refused or wasted. The answer is sorted by relevance, as
// Scopus sorts newest first on its own and the extra year then filled the whole answer (issue #1121). The words and, or
// and not are left out of the string, as Scopus reads them as operators and refuses "a AND and AND b" (issue #1122). A
// request asks for at most PageSize records, the most this service level gives, and the rest is fetched page by page with
// start; every page is kept as its own raw answer (issue #1123). A page that fails fails the whole search. The sort is
// part of SearchScope, so the search cache gives no answer that was fetched newest first. ScopusQuery builds the string:
// words the string coordinates with "and" or "or" are one OR block (issue #1203), also marked in SearchScope. A string
// written as concept blocks (BooleanQuery, issue #1027) is sent as TITLE-ABS-KEY(...) instead, so the blocks are matched
// in titles, abstracts and keywords rather than anywhere in the full text.
// The STANDARD view has no abstract (dc:description is absent), and a record without one has an empty abstract: the
// document type or a "no abstract" line is never written in its place, as it was screened and cited as if it were text
// (issues #1170, #1197, #1198). The run fills the abstract from another source's copy with the same DOI (AbstractFill).
public class ElsevierSource : IAcademicSource
{
    public const int PageSize = 25;
    private static readonly HttpClient _httpClient = CreateClient();
    private readonly HttpClient _client;
    private readonly string _apiKey;
    private readonly List<string> _raw = new();
    public string SourceName => "ScienceDirect API";

    public IReadOnlyList<string> LastRawResponses => _raw;

    public SearchYears Years { get; }

    public ElsevierSource(string apiKey, SearchYears years = default, HttpClient? client = null)
    {
        _apiKey = apiKey;
        Years = years;
        _client = client ?? _httpClient;
    }

    public string SearchScope => Years.Active ? $"{Scope} {Years.Scope}" : Scope;

    private const string Scope = "sort:relevancy or-blocks";

    public string QueryUrl(string query, int maxResults, int start = 0)
    {
        string search = BooleanQuery.TryParse(query) is { } blocks
            ? Uri.EscapeDataString(blocks.ForScopus())
            : $"ALL({Uri.EscapeDataString(ScopusQuery.Build(BooleanQuery.Words(query)))})";
        int count = Math.Clamp(maxResults - start, 1, PageSize);
        return $"https://api.elsevier.com/content/search/scopus?query={search}&count={count}&view=STANDARD&sort=relevancy"
            + (start > 0 ? $"&start={start}" : "")
            + (Years.Active ? $"&date={Years.From}-{Years.To + 1}" : "");
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        client.DefaultRequestHeaders.Add("Accept", "application/json");
        return client;
    }

    public async Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
    {
        _raw.Clear();
        var papers = new List<AcademicPaper>();
        AppLog.For<ElsevierSource>().LogDebug("Querying Scopus: {Query}", query);

        try
        {
            for (int start = 0; start < maxResults; start += PageSize)
            {
                var page = Parse(await FetchPageAsync(QueryUrl(query, maxResults, start)), DateTime.UtcNow);
                papers.AddRange(page);
                if (page.Count < Math.Min(PageSize, maxResults - start)) break;
            }
            return papers;
        }
        catch (Exception ex)
        {
            _raw.Clear();
            throw new InvalidOperationException($"Scopus query pipeline failed: {ex.Message}");
        }
    }

    private async Task<string> FetchPageAsync(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-ELS-APIKey", _apiKey);
        using var response = await _client.SendAsync(request);
        AppLog.For<ElsevierSource>().LogDebug("Scopus answered {Status}", response.StatusCode);

        string jsonResponse = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Elsevier Gateway Refused Request. Code {(int)response.StatusCode}. Details: {jsonResponse}");

        _raw.Add(string.IsNullOrEmpty(_apiKey) ? jsonResponse : jsonResponse.Replace(_apiKey, "[key removed]", StringComparison.Ordinal));
        return jsonResponse;
    }

    public static List<AcademicPaper> Parse(string json, DateTime today)
    {
        var papers = new List<AcademicPaper>();
        using JsonDocument doc = JsonDocument.Parse(json);

        if (SourceJson.Has(doc.RootElement, "search-results", JsonValueKind.Object, out var results) &&
            SourceJson.Has(results, "entry", JsonValueKind.Array, out var entries))
        {
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                if (entry.TryGetProperty("error", out _)) continue;

                string id = Str(entry, "dc:identifier") is { Length: > 0 } idText ? idText : Guid.NewGuid().ToString();
                string title = Str(entry, "dc:title") is { Length: > 0 } t ? t : "Untitled Document";

                string abstractText = entry.TryGetProperty("dc:description", out var descProp) && descProp.ValueKind == JsonValueKind.String
                    ? SourceJson.Text(descProp).Trim() : "";

                string? doi = Str(entry, "prism:doi") is { Length: > 0 } d ? d : null;
                string journalName = Str(entry, "prism:publicationName") is { Length: > 0 } j ? j : "Scopus Indexed Journal";

                papers.Add(new AcademicPaper(
                    Id: id,
                    Title: title,
                    Abstract: abstractText,
                    PublishedDate: $"Published: {Year(Str(entry, "prism:coverDate"), doi, today)}",
                    Authors: Authors(entry),
                    JournalSource: journalName,
                    Doi: doi
                ));
            }
        }
        return papers;
    }

    public static string Year(string coverDate, string? doi, DateTime today)
    {
        bool dated = DateTime.TryParseExact(coverDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cover);
        if (!dated) return coverDate.Length >= 4 && Regex.IsMatch(coverDate[..4], @"^\d{4}$") ? coverDate[..4] : "N/A";
        if (cover.Date <= today.Date) return cover.Year.ToString(CultureInfo.InvariantCulture);
        var online = Regex.Match(doi ?? "", @"^10\.1016/j\.[a-z0-9]+\.((?:19|20)\d{2})\.", RegexOptions.IgnoreCase);
        return online.Success && int.Parse(online.Groups[1].Value, CultureInfo.InvariantCulture) <= today.Year ? online.Groups[1].Value : "in press";
    }

    private static List<string> Authors(JsonElement entry)
    {
        var authors = new List<string>();
        if (entry.TryGetProperty("author", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in list.EnumerateArray())
            {
                if (a.ValueKind != JsonValueKind.Object) continue;
                string given = Str(a, "given-name"), surname = Str(a, "surname");
                string name = surname.Length > 0 ? (given.Length > 0 ? $"{surname}, {given}" : surname) : Str(a, "authname");
                if (name.Length > 0) authors.Add(name);
            }
            if (authors.Count > 0) return authors;
        }
        string creator = Str(entry, "dc:creator");
        if (creator.Length > 0)
        {
            authors.Add(creator);
            authors.Add(ApaCitationBuilder.EtAl);
        }
        return authors;
    }

    private static string Str(JsonElement e, string name) => SourceJson.Str(e, name).Trim();
}
