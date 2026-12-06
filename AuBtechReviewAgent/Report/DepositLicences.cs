using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// What the deposit archive may share of the sources: which raw answers come from open services, and which downloaded
// papers carry an open licence. Open services are those whose answers anyone may share: OpenAlex (CC0, also the source
// of seed and chaining answers), arXiv metadata (CC0), Crossref metadata (no restrictions) and Unpaywall (CC0).
// Licensed databases, whose terms forbid sharing their records, are checked first, so a name with both is left out. A
// paper counts as open only when an answer the run saved, from OpenAlex (the licence of each location) or Unpaywall
// (that of its best open-access location), gives it a Creative Commons or public-domain licence; nothing is looked up
// again, so the deposit is the same every time it is built. The ledger is read for the records whose DOI or OpenAlex id
// has an open licence, so a paper a licensed database titled differently is still found under the name its PDF was
// saved with, including a PDF named by its paper's key (#587). Anything the rules do not know is left out.
public sealed class DepositLicences
{
    private static readonly string[] OpenServices = { "openalex", "arxiv", "crossref", "unpaywall" };
    private static readonly string[] OpenPrefixes = { "seed-", "chain-" };

    private static readonly string[] LicensedServices = { "scopus", "sciencedirect", "elsevier", "ieee", "xplore", "wos", "webofscience", "clarivate", "springer", "wiley", "semantic", "s2" };

    private readonly HashSet<string> _dois = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _papers = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> OpenPapers => _papers;

    public static bool IsOpenAnswer(string fileName)
    {
        string name = fileName.ToLowerInvariant();
        var tokens = Regex.Split(name, "[^a-z0-9]+", RegexOptions.None, TimeSpan.FromSeconds(1)).Where(t => t.Length > 0).ToHashSet();
        if (LicensedServices.Any(tokens.Contains)) return false;
        return OpenServices.Any(tokens.Contains) || OpenPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal));
    }

    public static bool IsOpenLicence(string? licence) =>
        !string.IsNullOrWhiteSpace(licence) &&
        (licence.Trim().StartsWith("cc", StringComparison.OrdinalIgnoreCase) || licence.Trim().Equals("public-domain", StringComparison.OrdinalIgnoreCase));

    public void ReadAnswer(string fileName, string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return; }
        var works = root?["results"] is JsonArray results ? results.OfType<JsonObject>() : root is JsonObject one ? new[] { one } : Enumerable.Empty<JsonObject>();
        foreach (var work in works)
        {
            string? licence = LicenceOf(work);
            if (!IsOpenLicence(licence)) continue;
            string evidence = $"{licence} (SourceResponses/{fileName})";
            if (BareDoi(Str(work, "doi")) is { } doi)
            {
                _dois.Add(doi);
                AddKeyed("", doi, evidence);
            }
            if (Str(work, "id") is { } id && id.Contains("openalex.org/", StringComparison.OrdinalIgnoreCase)) _ids.Add("OPENALEX_" + id.Split('/').Last());
            foreach (var title in new[] { Str(work, "display_name"), Str(work, "title") })
                if (!string.IsNullOrWhiteSpace(title)) _papers.TryAdd(FullTextDownloader.PdfFileName(title), evidence);
        }
    }

    public void ReadLedger(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return; }
        if (root != null) Walk(root);
    }

    private void Walk(JsonNode node)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item != null)
                {
                    Walk(item);
                }
            }
            return;
        }
        if (node is not JsonObject obj) return;
        string? title = Str(obj, "Title");
        if (!string.IsNullOrWhiteSpace(title))
        {
            string? paperId = Str(obj, "PaperId");
            bool open = (BareDoi(Str(obj, "Doi")) is { } doi && _dois.Contains(doi)) || (paperId != null && _ids.Contains(paperId));
            if (open)
            {
                const string why = "open licence of its DOI on file (SourceResponses/)";
                _papers.TryAdd(FullTextDownloader.PdfFileName(title), why);
                if (paperId != null) AddKeyed(paperId, Str(obj, "Doi"), why);
            }
        }
        foreach (var (_, value) in obj) if (value != null) Walk(value);
    }

    private void AddKeyed(string id, string? doi, string evidence)
    {
        _papers.TryAdd(FullTextFile.PdfName(id, doi), evidence);
        _papers.TryAdd(FullTextFile.RecordName(id, doi), evidence);
    }

    private static string? LicenceOf(JsonObject work)
    {
        foreach (var location in new[] { "best_oa_location", "primary_location" })
            if (work[location] is JsonObject loc && IsOpenLicence(Str(loc, "license"))) return Str(loc, "license");
        if (work["oa_locations"] is JsonArray locations)
            foreach (var loc in locations.OfType<JsonObject>())
                if (IsOpenLicence(Str(loc, "license"))) return Str(loc, "license");
        return null;
    }

    private static string? BareDoi(string? doi) =>
        string.IsNullOrWhiteSpace(doi) ? null : Regex.Replace(doi.Trim(), @"^https?://(dx\.)?doi\.org/", "", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)).ToLowerInvariant();

    private static string? Str(JsonObject obj, string name) =>
        obj.TryGetPropertyValue(name, out var v) && v is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
