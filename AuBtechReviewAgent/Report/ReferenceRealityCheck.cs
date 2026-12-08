using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AuBtechReviewAgent;

// The reference reality check: after the enrichment, each included study's finished reference is compared with what a
// bibliographic registry holds for it, so no reference in the paper names a work that does not exist or names it wrongly.
// A reference with a Crossref DOI is resolved at Crossref (api.crossref.org/works/{doi}), and at OpenAlex
// (works/doi:{doi}) when Crossref does not know it or does not answer; an arXiv preprint is resolved at the arXiv API
// by its number; a reference with neither is searched by title at Crossref (query.bibliographic) and then OpenAlex
// (search), and only a record whose title is close (word overlap of at least 0.9) counts as the same work. The title
// (same words, or a word overlap of at least 0.85), the first author's family name and the year (any of the record's
// print, online or issue years) are compared. The outcome is confirmed, a mismatch with each differing field, not
// found, or not checked when a service failed. A mismatch never changes the reference: it is shown to the reader.
// Answers are saved like the enrichment's (ReferenceEnricher.FetchSavedAsync) under the same names, so a record the
// enrichment fetched is not asked for again. No model is called (AGENTS.md rules 1 to 3); reference-reality.json keeps
// every lookup and verdict. Two first authors are the same when their family names are equal after normalising, so a
// family name of one or two initials ("V", "C M", as some IEEE records give it) matches itself (#1126).
// arXiv's year is the preprint's: when the reference cites a published version in another venue, an earlier arXiv year
// is not a difference (#1141). A later arXiv year, or another registry's year, still is. An author named twice in the
// reference is a fault whatever the registry says (#1140).
public sealed class ReferenceFieldDifference
{
    public string Field { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Registry { get; set; } = "";
}

public sealed class ReferenceRealityEntry
{
    public string PaperId { get; set; } = "";
    public string Title { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Doi { get; set; }
    public string Status { get; set; } = RealityStatus.NotFound;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Service { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? By { get; set; }
    public List<string> Compared { get; set; } = new();
    public List<ReferenceFieldDifference> Differences { get; set; } = new();
    public List<ReferenceLookupLog> Lookups { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; set; }
}

public static class RealityStatus
{
    public const string Confirmed = "confirmed";
    public const string Mismatch = "mismatch";
    public const string NotFound = "not found";
    public const string NotChecked = "not checked";
}

public sealed class ReferenceRealityFile
{
    public const string FileName = "reference-reality.json";
    public int Included { get; set; }
    public List<ReferenceRealityEntry> References { get; set; } = new();
}

public sealed record RegistryRecord(string Service, string Title, string FirstAuthor, IReadOnlyList<int> Years);

public static class ReferenceRealityCheck
{
    public const string RepeatedAuthor = "repeated author";

    public const double SameTitleOverlap = 0.85;
    public const double FoundByTitleOverlap = 0.9;

    public static async Task<ReferenceRealityFile> CheckAsync(IReadOnlyList<ScreeningLog> included, string runFolder,
        Func<string, Task<string>> get, Func<string, string> crossrefCredentials, Func<string, string> openAlexCredentials)
    {
        var file = new ReferenceRealityFile { Included = included.Count };
        foreach (var log in included)
            file.References.Add(await CheckOneAsync(log, runFolder, get, crossrefCredentials, openAlexCredentials));
        return file;
    }

    private static async Task<ReferenceRealityEntry> CheckOneAsync(ScreeningLog log, string runFolder, Func<string, Task<string>> get,
        Func<string, string> crossref, Func<string, string> openAlex)
    {
        string? doi = ReferenceEnricher.BareDoi(log.Doi);
        bool arxivDoi = doi?.StartsWith("10.48550/", StringComparison.OrdinalIgnoreCase) == true;
        string? arxivId = log.Details?.ArxivId ?? ReferenceDetails.ArxivIdOf(log.Doi, log.PaperId, log.Url);
        var entry = new ReferenceRealityEntry { PaperId = log.PaperId, Title = log.Title, Doi = doi };
        RegistryRecord? record = null;
        try
        {
            if (doi != null && !arxivDoi)
            {
                entry.By = "DOI";
                record = await AskAsync(entry, runFolder, get, ReferenceAnswers.Crossref, $"https://api.crossref.org/works/{ReferenceEnricher.EscapeDoi(doi)}", FromCrossref, crossref)
                    ?? await AskAsync(entry, runFolder, get, ReferenceAnswers.OpenAlex, $"https://api.openalex.org/works/doi:{ReferenceEnricher.EscapeDoi(doi)}", FromOpenAlex, openAlex);
            }
            else if (arxivId != null)
            {
                entry.By = "arXiv number";
                record = await AskAsync(entry, runFolder, get, ReferenceAnswers.Arxiv, $"https://export.arxiv.org/api/query?id_list={Uri.EscapeDataString(arxivId)}", FromArxiv, u => u);
            }
            else if (!string.IsNullOrWhiteSpace(log.Title))
            {
                entry.By = "title";
                string q = Uri.EscapeDataString(log.Title);
                record = await AskAsync(entry, runFolder, get, ReferenceAnswers.Crossref, $"https://api.crossref.org/works?query.bibliographic={q}&rows=5", b => Closest(CrossrefItems(b), log.Title), crossref)
                    ?? await AskAsync(entry, runFolder, get, ReferenceAnswers.OpenAlex, $"https://api.openalex.org/works?search={q}&per-page=5", b => Closest(OpenAlexItems(b), log.Title), openAlex);
            }
        }
        catch (Exception ex) when (ex is JsonException or System.Xml.XmlException)
        {
            record = null;
        }
        if (record == null)
        {
            var failed = entry.Lookups.Where(l => l.Status.StartsWith("failed", StringComparison.Ordinal) || l.Status.Contains("could not be read", StringComparison.Ordinal)).ToList();
            entry.Status = entry.Lookups.Count == 0 ? RealityStatus.NotChecked : failed.Count > 0 ? RealityStatus.NotChecked : RealityStatus.NotFound;
            entry.Reason = entry.Lookups.Count == 0 ? "the reference has no DOI, arXiv number or title to look up"
                : failed.Count > 0 ? $"{string.Join(" and ", failed.Select(l => l.Service).Distinct())} did not answer ({failed[0].Status})"
                : $"no record {(entry.By == "title" ? "with a close title" : "of it")} was found at {string.Join(" or ", entry.Lookups.Select(l => l.Service).Distinct())}";
            return entry;
        }
        entry.Service = record.Service;
        Compare(entry, log, record);
        return entry;
    }

    public static void Compare(ReferenceRealityEntry entry, ScreeningLog log, RegistryRecord record)
    {
        entry.Compared.Clear();
        entry.Differences.Clear();
        if (record.Title.Length > 0 && log.Title.Length > 0)
        {
            entry.Compared.Add("title");
            if (!TitlesMatch(log.Title, record.Title)) entry.Differences.Add(new() { Field = "title", Reference = log.Title, Registry = record.Title });
        }
        string first = (log.Authors ?? new()).FirstOrDefault(a => !a.Trim().Equals(ApaCitationBuilder.EtAl, StringComparison.OrdinalIgnoreCase))?.Trim() ?? "";
        if (first.Length > 0 && record.FirstAuthor.Length > 0)
        {
            entry.Compared.Add("first author");
            if (!SameFirstAuthor(first, record.FirstAuthor))
                entry.Differences.Add(new() { Field = "first author", Reference = FamilyOf(first), Registry = FamilyOf(record.FirstAuthor) });
        }
        var repeated = (log.Authors ?? new()).Select(ApaCitationBuilder.FormatAuthor).Where(a => a.Length > 0 && a != ApaCitationBuilder.EtAl)
            .GroupBy(a => a, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repeated != null) entry.Differences.Add(new() { Field = RepeatedAuthor, Reference = repeated.Key, Registry = "" });
        if (log.Year > 0 && record.Years.Count > 0)
        {
            entry.Compared.Add("year");
            bool earlierPreprint = record.Service == ReferenceAnswers.Arxiv && record.Years.All(y => y < log.Year)
                && !string.IsNullOrWhiteSpace(log.VenueName) && !log.VenueName.Contains("arxiv", StringComparison.OrdinalIgnoreCase);
            if (!record.Years.Contains(log.Year) && !earlierPreprint)
                entry.Differences.Add(new() { Field = "year", Reference = log.Year.ToString(CultureInfo.InvariantCulture),
                    Registry = string.Join(" or ", record.Years.Distinct().OrderBy(y => y).Select(y => y.ToString(CultureInfo.InvariantCulture))) });
        }
        entry.Status = entry.Differences.Count == 0 ? RealityStatus.Confirmed : RealityStatus.Mismatch;
    }

    private static async Task<RegistryRecord?> AskAsync(ReferenceRealityEntry entry, string runFolder, Func<string, Task<string>> get, string service, string url,
        Func<string, RegistryRecord?> parse, Func<string, string> credentials)
    {
        var lookup = new ReferenceLookupLog { Service = service, Url = url };
        entry.Lookups.Add(lookup);
        string? body = await ReferenceEnricher.FetchSavedAsync(get, runFolder, "reference", lookup, credentials);
        if (body == null) return null;
        try { return parse(body); }
        catch (Exception ex) when (ex is JsonException or System.Xml.XmlException)
        {
            lookup.Status += "; the answer could not be read";
            return null;
        }
    }

    public static bool TitlesMatch(string a, string b) => ReferenceAnswers.SameTitle(a, b) || Overlap(a, b) >= SameTitleOverlap;

    public static double Overlap(string? a, string? b)
    {
        var x = Words(a).ToHashSet();
        var y = Words(b).ToHashSet();
        return x.Count + y.Count == 0 ? 0 : 2.0 * x.Intersect(y).Count() / (x.Count + y.Count);
    }

    public static bool SameFirstAuthor(string reference, string registry)
    {
        string refName = string.Join(" ", Words(FamilyOf(reference)));
        if (refName.Length > 0 && refName == string.Join(" ", Words(FamilyOf(registry)))) return true;
        var refWords = Words(reference).ToHashSet();
        var regWords = Words(registry).ToHashSet();
        var refFamily = Words(FamilyOf(reference)).Where(w => w.Length > 1).ToList();
        var regFamily = Words(FamilyOf(registry)).Where(w => w.Length > 1).ToList();
        return (regFamily.Count > 0 && regFamily.All(refWords.Contains)) || (refFamily.Count > 0 && refFamily.All(regWords.Contains));
    }

    public static string FamilyOf(string name)
    {
        string n = (name ?? "").Trim();
        if (n.Contains(',')) return n.Split(',')[0].Trim();
        var parts = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "" : parts[^1].Trim('.');
    }

    public static IEnumerable<string> Words(string? s)
    {
        string folded = new string((s ?? "").Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return Regex.Replace(Regex.Replace(folded.ToLowerInvariant(), "<[^>]+>", " "), @"[^\p{L}\p{N}]+", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static RegistryRecord? Closest(IEnumerable<RegistryRecord> records, string title) =>
        records.Select(r => (Record: r, Score: ReferenceAnswers.SameTitle(r.Title, title) ? 1.0 : Overlap(r.Title, title)))
            .Where(r => r.Score >= FoundByTitleOverlap).OrderByDescending(r => r.Score).Select(r => r.Record).FirstOrDefault();

    public static RegistryRecord? FromCrossref(string json)
    {
        var answer = ReferenceAnswers.FromCrossref(json);
        if (answer == null) return null;
        using var doc = JsonDocument.Parse(json);
        var m = doc.RootElement.GetProperty("message");
        var years = new List<int>();
        foreach (var key in new[] { "published-print", "published-online", "issued", "published" })
            if (m.TryGetProperty(key, out var date) && date.ValueKind == JsonValueKind.Object && date.TryGetProperty("date-parts", out var parts)
                && parts.ValueKind == JsonValueKind.Array && parts.GetArrayLength() > 0 && parts[0].ValueKind == JsonValueKind.Array
                && parts[0].GetArrayLength() > 0 && parts[0][0].ValueKind == JsonValueKind.Number && parts[0][0].TryGetInt32(out int y) && y > 0 && !years.Contains(y))
                years.Add(y);
        return new RegistryRecord(ReferenceAnswers.Crossref, answer.Title, answer.Authors.FirstOrDefault() ?? "", years);
    }

    public static RegistryRecord? FromOpenAlex(string json)
    {
        var answer = ReferenceAnswers.FromOpenAlex(json);
        if (answer == null) return null;
        using var doc = JsonDocument.Parse(json);
        var years = doc.RootElement.TryGetProperty("publication_year", out var y) && y.ValueKind == JsonValueKind.Number && y.TryGetInt32(out int year) && year > 0
            ? new List<int> { year } : new List<int>();
        return new RegistryRecord(ReferenceAnswers.OpenAlex, answer.Title, answer.Authors.FirstOrDefault() ?? "", years);
    }

    public static RegistryRecord? FromArxiv(string xml)
    {
        var answer = ReferenceAnswers.FromArxiv(xml);
        if (answer == null) return null;
        XNamespace atom = "http://www.w3.org/2005/Atom";
        string published = XDocument.Parse(xml).Root?.Element(atom + "entry")?.Element(atom + "published")?.Value ?? "";
        var years = published.Length >= 4 && int.TryParse(published[..4], NumberStyles.None, CultureInfo.InvariantCulture, out int year) ? new List<int> { year } : new List<int>();
        return new RegistryRecord(ReferenceAnswers.Arxiv, answer.Title, answer.Authors.FirstOrDefault() ?? "", years);
    }

    public static IEnumerable<RegistryRecord> CrossrefItems(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("message", out var m) || !m.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return Array.Empty<RegistryRecord>();
        return items.EnumerateArray().Select(i => FromCrossref($"{{\"message\":{i.GetRawText()}}}")).OfType<RegistryRecord>().ToList();
    }

    public static IEnumerable<RegistryRecord> OpenAlexItems(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array) return Array.Empty<RegistryRecord>();
        return items.EnumerateArray().Select(i => FromOpenAlex(i.GetRawText())).OfType<RegistryRecord>().ToList();
    }
}
