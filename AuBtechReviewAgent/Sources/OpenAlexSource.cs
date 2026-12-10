using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// OpenAlex (openalex.org) as a source and as the citation index for chaining: a free, open catalogue of about 250 million
// works with DOIs, abstracts, venues, open-access links and citation links. It replaced the Google Scholar and
// ResearchGate route through SerpApi, which scraped sites whose terms do not allow it.
// Rules: the API key (OpenSources:OpenAlexApiKey) travels in an Authorization header, so it never appears in a URL, a log
// line or the archived raw answers. Chaining keeps its raw answers in a local list, as look-ups for several papers can run
// at once. A seed's pool costs one request per direction: MaxPoolPerDirection respects OpenAlex's limits (per-page at most
// 200, an OR filter at most 100 values). An odd entry or root is read as missing, so it does not cost a paper (#816).
// Preprint servers (type "repository") and arXiv get a blank venue, which the citation builder reads as a preprint; the
// DOI is stored bare like the other sources; abstracts arrive as an inverted index and are put back in word order.
// A search is limited to the run's years with the publication_year filter (issue #1114); chaining is not. The citation
// count of an included record whose own database gave none (IEEE Xplore) is looked up by DOI, so it can be a seed (#1195).
// A work's language (ISO 639-1) is kept as RecordLanguage reads it, for the rapid review's English-only rule (#1429).
// FindReviewsAsync asks for works of type "review" on the run's topic, up to its last year, for the earlier reviews (#1025).
// A string written as concept blocks (BooleanQuery, #1027) goes in search with its AND, OR and quotes, without wildcards.
public class OpenAlexSource : IAcademicSource, ICitationGraph
{
    private const string Api = "https://api.openalex.org";
    private readonly string _contactEmail;
    private readonly IDictionary<string, string>? _headers;
    private readonly List<string> _raw = new();

    public SearchYears Years { get; }

    public OpenAlexSource(string contactEmail = "", string apiKey = "", SearchYears years = default)
    {
        _contactEmail = contactEmail;
        _headers = AuthHeaders(apiKey);
        Years = years;
    }

    public string SearchScope => Years.Scope;

    public string QueryUrl(string query, int maxResults) =>
        $"{Api}/works?search={Uri.EscapeDataString(BooleanQuery.TryParse(query)?.ForOpenAlex() ?? BooleanQuery.Words(query))}&per-page={Math.Clamp(maxResults, 1, 200)}"
        + (Years.Active ? $"&filter=publication_year:{Years.From}-{Years.To}" : "");

    public static string ReviewsUrl(string query, int limit, int toYear) =>
        $"{Api}/works?search={Uri.EscapeDataString(query)}&filter=type:review{(toYear > 0 ? $",publication_year:<{toYear + 1}" : "")}&per-page={Math.Clamp(limit, 1, 50)}";

    public async Task<PriorReviewHits?> FindReviewsAsync(string query, int limit, int toYear)
    {
        string json = await GetAsync(ReviewsUrl(query, limit, toYear));
        return new PriorReviewHits(ParseWorks(json), json);
    }

    public static IDictionary<string, string>? AuthHeaders(string? apiKey) =>
        string.IsNullOrWhiteSpace(apiKey) ? null : new Dictionary<string, string> { ["Authorization"] = "Bearer " + apiKey.Trim() };

    private Task<string> GetAsync(string url) => OpenSourceHttp.GetStringAsync(OpenSourceHttp.WithMailto(url, _contactEmail), _headers);

    public string SourceName => "OpenAlex";
    public IReadOnlyList<string> LastRawResponses => _raw;

    public async Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
    {
        _raw.Clear();
        string json = await GetAsync(QueryUrl(query, maxResults));
        _raw.Add(json);
        return ParseWorks(json);
    }

    public Task<CitationNeighbours> GetCitationNeighboursAsync(string doi, int perDirection) => NeighboursAsync(doi, perDirection, perDirection);

    public const int MaxPoolPerDirection = 100;

    public async Task<int?> GetCitedByCountAsync(string doi)
    {
        string json = await GetAsync($"{Api}/works/doi:{Uri.EscapeDataString(doi)}?select=cited_by_count");
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Object && SourceJson.Int(doc.RootElement, "cited_by_count") is >= 0 and var n ? n : null;
    }

    public async Task<string?> GetAbstractAsync(string doi)
    {
        string json = await GetAsync($"{Api}/works/doi:{Uri.EscapeDataString(doi)}?select=abstract_inverted_index");
        using var doc = JsonDocument.Parse(json);
        string text = doc.RootElement.ValueKind == JsonValueKind.Object ? PlaceholderAbstract.Clean(RebuildAbstract(doc.RootElement)).Trim() : "";
        return text.Length == 0 ? null : text;
    }

    public Task<CitationNeighbours> GetCitationPoolAsync(string doi, int poolPerDirection)
    {
        int pool = Math.Clamp(poolPerDirection, 1, MaxPoolPerDirection);
        return NeighboursAsync(doi, pool, pool);
    }

    private async Task<CitationNeighbours> NeighboursAsync(string doi, int backwardCount, int forwardCount)
    {
        var raw = new List<string>();
        string workJson = await GetAsync($"{Api}/works/doi:{Uri.EscapeDataString(doi)}");
        raw.Add(workJson);

        var (id, referenced) = ParseWork(workJson, backwardCount);

        var backward = new List<AcademicPaper>();
        if (referenced.Count > 0)
        {
            string backJson = await GetAsync($"{Api}/works?filter=openalex:{string.Join("|", referenced)}&per-page={referenced.Count}");
            raw.Add(backJson);
            backward = ParseWorks(backJson);
        }

        var forward = new List<AcademicPaper>();
        if (id.Length > 0 && forwardCount > 0)
        {
            string fwdJson = await GetAsync($"{Api}/works?filter=cites:{id}&sort=cited_by_count:desc&per-page={forwardCount}");
            raw.Add(fwdJson);
            forward = ParseWorks(fwdJson);
        }
        return new CitationNeighbours(backward, forward, raw);
    }

    public static (string Id, List<string> Referenced) ParseWork(string workJson, int count)
    {
        using var doc = JsonDocument.Parse(workJson);
        var root = doc.RootElement;
        var referenced = SourceJson.Has(root, "referenced_works", JsonValueKind.Array, out var refs)
            ? refs.EnumerateArray().Select(r => ShortId(SourceJson.Text(r))).Where(r => r.Length > 0).Take(count).ToList()
            : new List<string>();
        return (ShortId(SourceJson.Str(root, "id")), referenced);
    }

    public static List<AcademicPaper> ParseWorks(string json)
    {
        var papers = new List<AcademicPaper>();
        using var doc = JsonDocument.Parse(json);
        if (!SourceJson.Has(doc.RootElement, "results", JsonValueKind.Array, out var results)) return papers;

        foreach (var w in results.EnumerateArray())
        {
            if (w.ValueKind != JsonValueKind.Object) continue;
            string id = ShortId(Str(w, "id"));
            if (id.Length == 0) continue;
            string title = Str(w, "display_name");
            if (title.Length == 0) title = Str(w, "title");

            int year = SourceJson.Int(w, "publication_year") ?? 0;
            int? citedBy = SourceJson.Int(w, "cited_by_count") is >= 0 and var cites ? cites : null;

            var authors = new List<string>();
            if (w.TryGetProperty("authorships", out var auths) && auths.ValueKind == JsonValueKind.Array)
                foreach (var a in auths.EnumerateArray())
                    if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("author", out var author)) { string n = Str(author, "display_name"); if (n.Length > 0) authors.Add(n); }

            string venue = "";
            if (w.TryGetProperty("primary_location", out var loc) && loc.ValueKind == JsonValueKind.Object
                && loc.TryGetProperty("source", out var src) && src.ValueKind == JsonValueKind.Object)
            {
                venue = Str(src, "display_name");
                if (Str(src, "type") == "repository" && !venue.Contains("arXiv", StringComparison.OrdinalIgnoreCase)) venue = "";
                if (venue.Contains("arXiv", StringComparison.OrdinalIgnoreCase)) venue = "";
            }

            string? doi = Str(w, "doi") is { Length: > 0 } d ? System.Text.RegularExpressions.Regex.Replace(d, @"^https?://(dx\.)?doi\.org/", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase) : null;
            string? pdf = null;
            if (w.TryGetProperty("best_oa_location", out var oa) && oa.ValueKind == JsonValueKind.Object) pdf = SourceJson.Web(NullIfEmpty(Str(oa, "pdf_url")));

            papers.Add(new AcademicPaper(
                Id: $"OPENALEX_{id}",
                Title: title,
                Abstract: RebuildAbstract(w),
                PublishedDate: year > 0 ? $"Published: {year}" : "Published: ",
                Authors: authors,
                JournalSource: venue,
                Doi: doi,
                Url: SourceJson.Web($"https://openalex.org/{id}"),
                PdfUrl: pdf,
                CitedByCount: citedBy,
                Language: RecordLanguage.Normalize(Str(w, "language"))));
        }
        return papers;
    }

    public static string RebuildAbstract(JsonElement work)
    {
        if (!work.TryGetProperty("abstract_inverted_index", out var inv) || inv.ValueKind != JsonValueKind.Object) return "";
        var positions = new SortedDictionary<int, string>();
        foreach (var word in inv.EnumerateObject())
            if (word.Value.ValueKind == JsonValueKind.Array)
                foreach (var pos in word.Value.EnumerateArray())
                    if (SourceJson.Int(pos) is { } at) positions[at] = SourceJson.Name(word);
        return string.Join(" ", positions.Values);
    }

    private static string ShortId(string? openAlexUrl) =>
        string.IsNullOrWhiteSpace(openAlexUrl) ? "" : openAlexUrl.Trim().Split('/').Last();

    private static string Str(JsonElement e, string name) => SourceJson.Str(e, name);

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
}
