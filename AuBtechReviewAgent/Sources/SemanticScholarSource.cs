using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The Semantic Scholar Academic Graph API (api.semanticscholar.org) as a source: free, strong in computer science, with
// abstracts, DOIs and open-access PDF links. It works without a key on a shared rate limit; a key is optional.
// It rate-limits per key, and callers without one share a pool that often answers 429, so requests from every run in the
// app go one at a time, 1 s apart with a key and 3 s without. An arXiv paper without a publisher DOI gets its arXiv
// DataCite DOI, and an arXiv venue is left blank so the paper reads as a preprint. The run's years go in the year
// parameter (issue #1114). Its relevance search has no Boolean logic, so a string written as concept blocks is sent as
// the first term of each block (BooleanQuery.Plain, issue #1027).
public class SemanticScholarSource : IAcademicSource
{
    private const string Fields = "title,abstract,year,authors,venue,externalIds,openAccessPdf,url,publicationTypes,citationCount";
    private readonly string _apiKey;
    private readonly List<string> _raw = new();

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastRequestUtc = DateTime.MinValue;

    public SearchYears Years { get; }

    public SemanticScholarSource(string apiKey = "", SearchYears years = default)
    {
        _apiKey = apiKey;
        Years = years;
    }

    public string SearchScope => Years.Scope;

    public string QueryUrl(string query, int maxResults) =>
        $"https://api.semanticscholar.org/graph/v1/paper/search?query={Uri.EscapeDataString(BooleanQuery.TryParse(query)?.Plain() ?? BooleanQuery.Words(query))}&limit={Math.Clamp(maxResults, 1, 100)}&fields={Fields}"
        + (Years.Active ? $"&year={Years.From}-{Years.To}" : "");

    private static async Task<string> GetSpacedAsync(string url, Dictionary<string, string>? headers, TimeSpan spacing)
    {
        await Gate.WaitAsync();
        try
        {
            var wait = _lastRequestUtc + spacing - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            try { return await OpenSourceHttp.GetStringAsync(url, headers); }
            finally { _lastRequestUtc = DateTime.UtcNow; }
        }
        finally { Gate.Release(); }
    }

    public string SourceName => "Semantic Scholar";
    public IReadOnlyList<string> LastRawResponses => _raw;

    public async Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
    {
        _raw.Clear();
        string url = QueryUrl(query, maxResults);
        bool hasKey = SourceCatalog.IsUsableKey(_apiKey);
        var headers = hasKey ? new Dictionary<string, string> { ["x-api-key"] = _apiKey } : null;
        string json = await GetSpacedAsync(url, headers, TimeSpan.FromSeconds(hasKey ? 1 : 3));
        _raw.Add(json);
        return Parse(json);
    }

    public static List<AcademicPaper> Parse(string json)
    {
        var papers = new List<AcademicPaper>();
        using var doc = JsonDocument.Parse(json);
        if (!SourceJson.Has(doc.RootElement, "data", JsonValueKind.Array, out var data)) return papers;

        foreach (var p in data.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Object) continue;
            string id = Str(p, "paperId");
            if (id.Length == 0) continue;
            int year = SourceJson.Int(p, "year") ?? 0;
            int? citedBy = SourceJson.Int(p, "citationCount") is >= 0 and var cites ? cites : null;

            var authors = SourceJson.Has(p, "authors", JsonValueKind.Array, out var a)
                ? a.EnumerateArray().Select(x => Str(x, "name")).Where(n => n.Length > 0).ToList()
                : new List<string>();

            string? doi = null, arxiv = null;
            if (SourceJson.Has(p, "externalIds", JsonValueKind.Object, out var ext))
            {
                doi = Str(ext, "DOI") is { Length: > 0 } d ? d : null;
                arxiv = Str(ext, "ArXiv") is { Length: > 0 } x ? x : null;
            }
            if (doi == null && arxiv != null) doi = $"10.48550/arXiv.{arxiv}";

            string venue = Str(p, "venue");
            if (venue.Contains("arXiv", StringComparison.OrdinalIgnoreCase)) venue = "";

            string? pdf = SourceJson.Has(p, "openAccessPdf", JsonValueKind.Object, out var oa) ? SourceJson.Web(Str(oa, "url")) : null;

            papers.Add(new AcademicPaper(
                Id: $"S2_{id}",
                Title: Str(p, "title"),
                Abstract: Str(p, "abstract"),
                PublishedDate: year > 0 ? $"Published: {year}" : "Published: ",
                Authors: authors,
                JournalSource: venue,
                Doi: doi,
                Url: SourceJson.Web(Str(p, "url")) ?? SourceJson.Web($"https://www.semanticscholar.org/paper/{id}"),
                PdfUrl: pdf,
                CitedByCount: citedBy));
        }
        return papers;
    }

    private static string Str(JsonElement e, string name) => SourceJson.Str(e, name);
}
