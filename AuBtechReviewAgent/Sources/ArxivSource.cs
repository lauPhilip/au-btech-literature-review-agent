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

public class ArxivSource : IAcademicSource
{
    public string SourceName => "arXiv API";
    private readonly List<string> _raw = new();
    public IReadOnlyList<string> LastRawResponses => _raw;

    // arXiv asks API clients for one request at a time, about three seconds apart, and answers bursts with
    // 503. A run sends several search strings and several runs can be active, so every request in the app
    // goes through one gate, spaced out, with the shared wait-and-retry on 429/5xx (OpenSourceHttp).
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastRequestUtc = DateTime.MinValue;

    private readonly HttpClient? _client;
    private readonly TimeSpan _spacing;
    private readonly Func<int, TimeSpan>? _backoff;

    /// <summary>The subject categories the search is limited to (issue #774); empty: every field of arXiv.</summary>
    public IReadOnlyList<string> Categories { get; }

    /// <summary>The category limit, so a cached answer of a search without it (or with others) is not reused.</summary>
    public string SearchScope => Categories.Count == 0 ? "" : ArxivCategories.QueryClause(Categories);

    /// <summary>Creates the arXiv source; the parameters other than <paramref name="categories"/> are only set by tests.</summary>
    /// <param name="client">Test hook: the HTTP client (default: the shared OpenSourceHttp client).</param>
    /// <param name="spacing">Minimum time between two arXiv requests (default 3 seconds).</param>
    /// <param name="backoff">Test hook: wait before retry n (default: OpenSourceHttp's 3, 6, 12, 24 seconds).</param>
    /// <param name="categories">arXiv subject categories to limit the search to; codes of another shape are left out.</param>
    public ArxivSource(HttpClient? client = null, TimeSpan? spacing = null, Func<int, TimeSpan>? backoff = null,
        IEnumerable<string>? categories = null)
    {
        _client = client;
        _spacing = spacing ?? TimeSpan.FromSeconds(3);
        _backoff = backoff;
        Categories = ArxivCategories.Normalize(categories);
    }

    /// <summary>
    /// The query address. Without categories it is unchanged. With them, the string is put in brackets so the category
    /// clause limits all of it, not only its last word: (all:string) AND (cat:cs.SE OR cat:cs.AI).
    /// </summary>
    public string QueryUrl(string query, int maxResults)
    {
        string encodedQuery = Uri.EscapeDataString(query);
        string search = Categories.Count == 0
            ? $"all:{encodedQuery}"
            : $"%28all:{encodedQuery}%29+AND+%28{ArxivCategories.QueryClause(Categories)}%29";
        return $"https://export.arxiv.org/api/query?search_query={search}&max_results={maxResults}";
    }

    /// <summary>One request at a time across the whole app, at least <paramref name="spacing"/> after the previous one.</summary>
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

    /// <summary>One request to the arXiv API through the app's spaced gate, as the reference enrichment asks by arXiv number.</summary>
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
            // A malformed entry is skipped; network errors propagate so the search log shows the source as failed.
            AppLog.For<ArxivSource>().LogWarning("arXiv response could not be parsed: {Message}", ex.Message);
        }

        return papers;
    }

    /// <summary>
    /// Reads the entries of one arXiv Atom answer into <paramref name="papers"/>, one by one, so that the entries read before
    /// a fault stay. Public for unit tests.
    /// </summary>
    public static void ParseInto(string xmlContent, List<AcademicPaper> papers)
    {
        // An Atom feed has no document type declaration; refusing one is what keeps entities (and any external file or
        // address they name) out of the answer, whatever the reader's defaults are (issue #816).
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

            // Every arXiv paper has an official DataCite DOI of the form 10.48550/arXiv.<id> (no version
            // suffix). Previously the raw id ("2607.02703v1") was pasted after https://doi.org/, which
            // produced a link that does not resolve.
            string arxivId = id.Split("/abs/").Last();
            string bareArxivId = Regex.Replace(arxivId, @"v\d+$", "");
            string? arxivDoi = Regex.IsMatch(bareArxivId, @"^\d{4}\.\d{4,5}$") ? $"10.48550/arXiv.{bareArxivId}" : null;
            // When the authors gave the published version's DOI (<arxiv:doi>), that is the DOI of the venue in
            // journal_ref, so it goes in the reference; the arXiv DOI would point to the preprint (issue #151).
            string? publisherDoi = (entry.Element(arxivNs + "doi")?.Value ?? "")
                .Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(d => Regex.IsMatch(d, @"^10\.\d{4,9}/\S+$"));
            string? doi = publisherDoi ?? arxivDoi;
            string landingUrl = $"https://arxiv.org/abs/{arxivId}";

            papers.Add(new AcademicPaper(id, title, summary, $"Published: {publishedYear}", authors, journalRef, doi, landingUrl));
        }
    }
}
