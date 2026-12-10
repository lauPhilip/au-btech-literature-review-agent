using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Crossref (api.crossref.org) as a source: the DOI registration agency's open metadata for about 160 million records.
// Best for exact bibliographic metadata of published papers; abstracts are often missing. Only research outputs are
// asked for: journal and proceedings articles and posted preprints. Abstracts come as JATS XML and are reduced to plain
// text; some publishers deposit escaped HTML inside the JATS, which only becomes a tag after decoding (seen in a live
// answer), so tags are removed again after decoding. The run's years join the filter as from-pub-date and until-pub-date
// (issue #1114). The language field, where the publisher deposited one, is kept for the rapid review (#1429). Crossref
// ranks by keywords without Boolean logic, so a concept-block string is sent as the first term of each block (#1027).
public class CrossrefSource : IAcademicSource
{
    private readonly string _contactEmail;
    private readonly List<string> _raw = new();

    public SearchYears Years { get; }

    public CrossrefSource(string contactEmail = "", SearchYears years = default)
    {
        _contactEmail = contactEmail;
        Years = years;
    }

    public string SearchScope => Years.Scope;

    public string QueryUrl(string query, int maxResults) => OpenSourceHttp.WithMailto(
        $"https://api.crossref.org/works?query.bibliographic={Uri.EscapeDataString(BooleanQuery.TryParse(query)?.Plain() ?? BooleanQuery.Words(query))}&rows={Math.Clamp(maxResults, 1, 100)}" +
        "&filter=type:journal-article,type:proceedings-article,type:posted-content" +
        (Years.Active ? $",from-pub-date:{Years.From},until-pub-date:{Years.To}" : "") +
        "&select=DOI,title,author,container-title,issued,type,abstract,URL,link,is-referenced-by-count,language",
        _contactEmail);

    public string SourceName => "Crossref";
    public IReadOnlyList<string> LastRawResponses => _raw;

    public async Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5)
    {
        _raw.Clear();
        string url = QueryUrl(query, maxResults);
        string json = await OpenSourceHttp.GetStringAsync(url);
        _raw.Add(json);
        return Parse(json);
    }

    public static List<AcademicPaper> Parse(string json)
    {
        var papers = new List<AcademicPaper>();
        using var doc = JsonDocument.Parse(json);
        if (!SourceJson.Has(doc.RootElement, "message", JsonValueKind.Object, out var msg) || !SourceJson.Has(msg, "items", JsonValueKind.Array, out var items))
            return papers;

        foreach (var it in items.EnumerateArray())
        {
            if (it.ValueKind != JsonValueKind.Object) continue;
            string doi = Str(it, "DOI");
            if (doi.Length == 0) continue;

            var authors = SourceJson.Has(it, "author", JsonValueKind.Array, out var a)
                ? a.EnumerateArray().Select(x => $"{Str(x, "given")} {Str(x, "family")}".Trim()).Where(n => n.Length > 0).ToList()
                : new List<string>();

            int year = 0;
            if (SourceJson.Has(it, "issued", JsonValueKind.Object, out var issued) && SourceJson.Has(issued, "date-parts", JsonValueKind.Array, out var parts) && parts.GetArrayLength() > 0)
            {
                var first = parts[0];
                if (first.ValueKind == JsonValueKind.Array && first.GetArrayLength() > 0) year = SourceJson.Int(first[0]) ?? 0;
            }

            string type = Str(it, "type");
            int? citedBy = SourceJson.Int(it, "is-referenced-by-count") is >= 0 and var cites ? cites : null;
            string venue = type == "posted-content" ? "" : First(it, "container-title");

            string? pdf = null;
            if (SourceJson.Has(it, "link", JsonValueKind.Array, out var links))
                pdf = links.EnumerateArray()
                    .Where(l => Str(l, "content-type") == "application/pdf" && Str(l, "content-version") == "vor")
                    .Select(l => SourceJson.Web(Str(l, "URL"))).FirstOrDefault(u => u != null);

            papers.Add(new AcademicPaper(
                Id: $"CROSSREF_{doi.ToLowerInvariant()}",
                Title: First(it, "title"),
                Abstract: StripJats(Str(it, "abstract")),
                PublishedDate: year > 0 ? $"Published: {year}" : "Published: ",
                Authors: authors,
                JournalSource: venue,
                Doi: doi,
                Url: SourceJson.Web(Str(it, "URL")) ?? SourceJson.Web($"https://doi.org/{doi}"),
                PdfUrl: pdf,
                CitedByCount: citedBy,
                Language: RecordLanguage.Normalize(Str(it, "language"))));
        }
        return papers;
    }

    public static string StripJats(string jats)
    {
        if (string.IsNullOrWhiteSpace(jats)) return "";
        string text = Regex.Replace(jats, "<jats:title>.*?</jats:title>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        for (int pass = 0; pass < 2; pass++)
        {
            text = Regex.Replace(text, "<[^>]+>", " ");
            text = WebUtility.HtmlDecode(text);
        }
        text = Regex.Replace(text, "<[^>]+>", " ");
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static string First(JsonElement e, string name) =>
        SourceJson.Has(e, name, JsonValueKind.Array, out var v) && v.GetArrayLength() > 0 ? SourceJson.Text(v[0]) : "";

    private static string Str(JsonElement e, string name) => SourceJson.Str(e, name);
}
