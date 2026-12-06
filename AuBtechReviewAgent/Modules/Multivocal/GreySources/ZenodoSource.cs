using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Reports, theses, white papers and other documents on Zenodo, CERN's free open repository, through its public records
// API. Only grey literature is kept: reports, working papers, project deliverables, theses and software documentation.
// Journal articles, conference papers, preprints and books belong to the formal pool; data sets, software, images and
// slides are not written sources the review can quote. A record's kind is read from type/subtype in older answers and
// from an id such as "publication-report" in newer ones.
//
// Zenodo answers anonymous searches with at most 25 records a page and refuses a larger page with 400 (since November
// 2025; seen in a live run), so pages are read until there are enough grey records, the results run out or MaxPages is
// reached (100 records); more records are read than are kept. A query of several plain words is searched as a phrase,
// because Zenodo matches words in any field, so "context engineering" unquoted also finds records whose creator is
// called "context" (seen in a live check).
public sealed class ZenodoSource : IGreySource
{
    private const string Api = "https://zenodo.org/api";
    private readonly List<string> _raw = new();

    public string Key => "zenodo";
    public string Name => "Zenodo";
    public IReadOnlyList<string> LastRawResponses => _raw;

    public const int PageSize = 25;

    public const int MaxPages = 4;

    public static string SearchUrl(string query, int page = 1)
    {
        string q = query.Trim();
        if (q.Contains(' ') && !q.Contains('"') && !System.Text.RegularExpressions.Regex.IsMatch(q, @"\b(AND|OR|NOT)\b|[:()*]"))
            q = $"\"{q}\"";
        return $"{Api}/records?q={Uri.EscapeDataString(q)}&size={PageSize}&page={Math.Max(page, 1)}&sort=bestmatch";
    }

    public async Task<List<GreyRecord>> SearchAsync(string query, int maxResults)
    {
        _raw.Clear();
        var records = new List<GreyRecord>();
        for (int page = 1; page <= MaxPages && records.Count < maxResults; page++)
        {
            string json = await GreySourceHttp.GetAsync(SearchUrl(query, page));
            _raw.Add(json);
            records.AddRange(Parse(json));
            if (HitsOnPage(json) < PageSize) break;
        }
        return records.Take(maxResults).ToList();
    }

    public static int HitsOnPage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("hits", out var outer) && outer.TryGetProperty("hits", out var hits) && hits.ValueKind == JsonValueKind.Array
            ? hits.GetArrayLength()
            : 0;
    }

    public static List<GreyRecord> Parse(string json)
    {
        var records = new List<GreyRecord>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("hits", out var outer) || !outer.TryGetProperty("hits", out var hits) || hits.ValueKind != JsonValueKind.Array) return records;
        foreach (var hit in hits.EnumerateArray())
        {
            if (!hit.TryGetProperty("metadata", out var meta)) continue;
            string kind = KindOf(meta);
            if (kind.Length == 0) continue;
            string url = hit.TryGetProperty("links", out var links) ? GreySourceHttp.WebAddress(GreyJson.Str(links, "self_html")) : "";
            if (url.Length == 0) url = GreySourceHttp.WebAddress($"https://zenodo.org/records/{GreyJson.Raw(hit, "id")}");
            string title = GreyJson.Str(meta, "title");
            if (title.Length == 0) continue;
            string creators = meta.TryGetProperty("creators", out var c) && c.ValueKind == JsonValueKind.Array
                ? string.Join("; ", c.EnumerateArray().Select(x => GreyJson.Str(x, "name")).Where(n => n.Length > 0).Take(5))
                : "";
            records.Add(new GreyRecord(
                $"zenodo:{GreyJson.Raw(hit, "id")}",
                title,
                GreySourceHttp.PlainText(GreyJson.Str(meta, "description")),
                url,
                creators,
                "zenodo.org",
                kind,
                DateTime.TryParse(GreyJson.Str(meta, "publication_date"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null,
                GreySourceHttp.Signals()));
        }
        return records;
    }

    public static string KindOf(JsonElement meta)
    {
        if (!meta.TryGetProperty("resource_type", out var rt)) return "";
        string id = GreyJson.Str(rt, "id");
        if (id.Length == 0) id = string.Join("-", new[] { GreyJson.Str(rt, "type"), GreyJson.Str(rt, "subtype") }.Where(s => s.Length > 0));
        return id switch
        {
            "publication-report" or "publication-technicalnote" or "publication-workingpaper" or "publication-deliverable" or "publication-whitepaper" => "white-papers",
            "publication-thesis" => "theses",
            "publication-softwaredocumentation" => "documentation",
            _ => "",
        };
    }
}
