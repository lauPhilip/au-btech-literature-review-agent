using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The arXiv API as a source: one search string in, the entries of its Atom answer out.
// arXiv asks clients for one request at a time, about three seconds apart, and answers bursts with 503, so every arXiv
// request in the app goes through one gate, spaced out, with the shared wait-and-retry of OpenSourceHttp. The reference
// enrichment uses the same gate (GetAsync). The constructor's client, spacing and backoff are test hooks.
// With subject categories (issue #774) the string is put in brackets so the category clause limits all of it, and
// SearchScope makes the search cache tell such a search apart from one without them. The run's years limit the search
// by submittedDate, the day of the first version (issue #1114).
// Rules: the Atom answer is read with document type declarations refused, so no entity can pull in a file or address
// (issue #816); a malformed entry is skipped but network errors propagate, so the search log shows the source as failed.
// Every arXiv paper has the DataCite DOI 10.48550/arXiv.<id> without the version suffix; when the authors gave the
// published version's DOI that one is used, as it belongs to the venue in journal_ref (issue #151). A string written as
// concept blocks (BooleanQuery, issue #1027) is sent with all: before every term, joined with its own AND and OR.
public class ArxivSource : IAcademicSource
{
    public string SourceName => "arXiv API";
    private readonly List<string> _raw = new();
    public IReadOnlyList<string> LastRawResponses => _raw;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastRequestUtc = DateTime.MinValue;

    private readonly HttpClient? _client;
    private readonly TimeSpan _spacing;
    private readonly Func<int, TimeSpan>? _backoff;

    public IReadOnlyList<string> Categories { get; }

    public SearchYears Years { get; }

    public string SearchScope => string.Join(" ", new[] { Categories.Count == 0 ? "" : ArxivCategories.QueryClause(Categories), Years.Scope }.Where(s => s.Length > 0));

    public ArxivSource(HttpClient? client = null, TimeSpan? spacing = null, Func<int, TimeSpan>? backoff = null,
        IEnumerable<string>? categories = null, SearchYears years = default)
    {
        Years = years;
        _client = client;
        _spacing = spacing ?? TimeSpan.FromSeconds(3);
        _backoff = backoff;
        Categories = ArxivCategories.Normalize(categories);
    }

    public string QueryUrl(string query, int maxResults)
    {
        string terms = BooleanQuery.TryParse(query) is { } blocks
            ? Uri.EscapeDataString(blocks.ForArxiv())
            : $"all:{Uri.EscapeDataString(BooleanQuery.Words(query))}";
        string search = Categories.Count == 0
            ? terms
            : $"%28{terms}%29+AND+%28{ArxivCategories.QueryClause(Categories)}%29";
        if (Years.Active)
            search = $"%28{search}%29+AND+submittedDate:%5B{Years.From}01010000+TO+{Years.To}12312359%5D";
        return $"https://export.arxiv.org/api/query?search_query={search}&max_results={maxResults}";
    }

    private static async Task<string> GetSpacedAsync(string url, TimeSpan spacing, HttpClient? client, Func<int, TimeSpan>? backoff)
    {
        await Gate.WaitAsync();
        try
        {
            var wait = _lastRequestUtc + spacing - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            try { return await OpenSourceHttp.GetStringAsync(url, backoff: backoff, client: client); }
            finally { _lastRequestUtc = DateTime.UtcNow; }
        }
        finally { Gate.Release(); }
    }

    public static Task<string> GetAsync(string url) => GetSpacedAsync(url, TimeSpan.FromSeconds(3), null, null);

    public async Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
    {
        _raw.Clear();
        var papers = new List<AcademicPaper>();
        string url = QueryUrl(query, maxResults);

        try
        {
            string xmlContent = await GetSpacedAsync(url, _spacing, _client, _backoff);
            _raw.Add(xmlContent);
            ParseInto(xmlContent, papers);
        }
        catch (Exception ex) when (ex is not HttpRequestException and not TaskCanceledException)
        {
            AppLog.For<ArxivSource>().LogWarning("arXiv response could not be parsed: {Message}", ex.Message);
        }

        return papers;
    }

    public static void ParseInto(string xmlContent, List<AcademicPaper> papers)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xmlContent), settings);
        XDocument doc = XDocument.Load(reader);
        
        XNamespace ns = "http://www.w3.org/2005/Atom";
        XNamespace arxivNs = "http://arxiv.org/schemas/atom"; 

        var entries = doc.Root?.Elements(ns + "entry") ?? Enumerable.Empty<XElement>();

        foreach (var entry in entries)
        {
            string id = entry.Element(ns + "id")?.Value ?? Guid.NewGuid().ToString();
            string title = entry.Element(ns + "title")?.Value?.Replace("\n", " ").Trim() ?? "Untitled";
            string summary = entry.Element(ns + "summary")?.Value?.Replace("\n", " ").Trim() ?? "No abstract provided.";
            
            string rawDate = entry.Element(ns + "published")?.Value ?? "";
            string publishedYear = !string.IsNullOrEmpty(rawDate) && rawDate.Length >= 4 
                ? rawDate.Substring(0, 4) 
                : "N/A";

            var authors = entry.Elements(ns + "author")
                .Select(a => a.Element(ns + "name")?.Value ?? "")
                .Where(name => !string.IsNullOrEmpty(name))
                .ToList();

            string journalRef = entry.Element(arxivNs + "journal_ref")?.Value?.Trim() ?? "";
            if (string.IsNullOrEmpty(journalRef))
            {
                journalRef = $"arXiv Preprint Repository (arXiv:{id.Split('/').Last()})";
            }

            string arxivId = id.Split("/abs/").Last();
            string bareArxivId = Regex.Replace(arxivId, @"v\d+$", "");
            string? arxivDoi = Regex.IsMatch(bareArxivId, @"^\d{4}\.\d{4,5}$") ? $"10.48550/arXiv.{bareArxivId}" : null;
            string? publisherDoi = (entry.Element(arxivNs + "doi")?.Value ?? "")
                .Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(d => Regex.IsMatch(d, @"^10\.\d{4,9}/\S+$"));
            string? doi = publisherDoi ?? arxivDoi;
            string landingUrl = $"https://arxiv.org/abs/{arxivId}";

            papers.Add(new AcademicPaper(id, title, summary, $"Published: {publishedYear}", authors, journalRef, doi, landingUrl));
        }
    }
}
