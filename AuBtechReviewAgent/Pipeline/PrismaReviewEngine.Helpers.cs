using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Small helpers of the engine: which databases can be queried with the server's keys plus the caller's own (the
// dashboard greys out a source without a key), the gateway for a SourceCatalog key (or the test hook's fake; arXiv may be
// limited to categories), and a gateway with the server's own keys for another module's search, such as the multivocal
// review's formal pool. A caller's key always wins over the server's. A run's sources are given its publication years,
// so each database is asked for those years only (issue #1114); another module's search gets none. Titles are normalised (lower case, no punctuation)
// for duplicate detection. A paper's chart category and platform come from the prefix of its source id; SCHOLAR_ and
// RG_ ids are from runs made before OpenAlex. SourceLabel names an included record found by citation chaining as such,
// not by the database whose id it carries (#1163).
public partial class PrismaReviewEngine
{
    public IReadOnlyDictionary<string, bool> GetSourceAvailability(UserApiKeys? userKeys)
    {
        var keys = ResolveKeys(userKeys);
        return SourceCatalog.All.ToDictionary(
            s => s.Key,
            s => s.KeyKind switch
            {
                SourceKeyKind.None => true,
                SourceKeyKind.Elsevier => SourceCatalog.IsUsableKey(keys.Elsevier),
                SourceKeyKind.Ieee => SourceCatalog.IsUsableKey(keys.Ieee),
                _ => false
            });
    }

    private IAcademicSource CreateSource(string key, string elsevier, string? ieee, string? scholar, IReadOnlyList<string>? arxivCategories = null, SearchYears years = default) =>
        SourceFactory?.Invoke(key) ?? BuiltInSource(key, elsevier, ieee, scholar, arxivCategories, years);

    public IAcademicSource BuiltInSource(string key, string elsevier, string? ieee, string? scholar, IReadOnlyList<string>? arxivCategories, SearchYears years) =>
        key switch
        {
            "arxiv" => new ArxivSource(categories: arxivCategories, years: years),
            "scopus" => new ElsevierSource(elsevier, years),
            "ieee" => new IeeeXploreSource(ieee!, years),
            "openalex" => new OpenAlexSource(OpenSources.ContactEmail, OpenSources.OpenAlexApiKey, years),
            "semanticscholar" => new SemanticScholarSource(scholar ?? OpenSources.SemanticScholarApiKey, years),
            "crossref" => new CrossrefSource(OpenSources.ContactEmail, years),
            _ => throw new InvalidOperationException($"Unknown source key '{key}'.")
        };

    public IAcademicSource? CreateServerSource(string key)
    {
        if (SourceCatalog.Find(key) is not { } option) return null;
        if (!GetSourceAvailability(null).TryGetValue(option.Key, out bool usable) || !usable) return null;
        var keys = ResolveKeys(null);
        return CreateSource(option.Key, keys.Elsevier, keys.Ieee, keys.Scholar);
    }

    private (string Mistral, string Elsevier, string? Ieee, string? Scholar) ResolveKeys(UserApiKeys? userKeys) => (
        !string.IsNullOrWhiteSpace(userKeys?.MistralApiKey) ? userKeys.MistralApiKey : _globalMistralKey,
        !string.IsNullOrWhiteSpace(userKeys?.ElsevierApiKey) ? userKeys.ElsevierApiKey : _globalElsevierKey,
        !string.IsNullOrWhiteSpace(userKeys?.IeeeApiKey) ? userKeys.IeeeApiKey : _globalIeeeKey,
        !string.IsNullOrWhiteSpace(userKeys?.ScholarApiKey) ? userKeys.ScholarApiKey : _globalScholarKey);

    public static string NormalizeTitle(string? title) =>
        Regex.Replace(Regex.Replace((title ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", " "), @"\s+", " ").Trim();

    public static (string Category, string Platform) SourceOfPaper(string paperId) => paperId switch
    {
        _ when paperId.StartsWith("SCOPUS_ID:") => ("ScienceDirect", "Scopus API"),
        _ when paperId.StartsWith("IEEE_") => ("IEEE", "IEEE Xplore API"),
        _ when paperId.StartsWith("OPENALEX_") => ("OpenAlex", "OpenAlex API"),
        _ when paperId.StartsWith("S2_") => ("SemanticScholar", "Semantic Scholar API"),
        _ when paperId.StartsWith("CROSSREF_") => ("Crossref", "Crossref API"),
        _ when paperId.StartsWith("SCHOLAR_") => ("Scholar", "Google Scholar API"),
        _ when paperId.StartsWith("RG_") => ("ResearchGate", "ResearchGate API"),
        _ => ("Arxiv", "arXiv API"),
    };

    public const string ChainingLabel = "Citation chaining";

    public static string SourceLabel(IncludedPaperMetricRow row) =>
        row.Origin is OriginCitations or OriginSeedChaining ? ChainingLabel : CategoryLabel(string.IsNullOrWhiteSpace(row.Category) ? "Other" : row.Category);

    public static string CategoryLabel(string category) => category switch
    {
        "Arxiv" => "arXiv",
        "ScienceDirect" => "ScienceDirect",
        "IEEE" => "IEEE Xplore",
        "SemanticScholar" => "Semantic Scholar",
        "Scholar" => "Google Scholar",
        _ => category,
    };

    private static string ClassifyVenueFromCitation(string? citation)
    {
        string c = citation ?? "";
        if (c.Contains("Proceedings of", StringComparison.OrdinalIgnoreCase) || c.Contains("Conference", StringComparison.OrdinalIgnoreCase)) return "Conferences";
        if (c.Contains("Transactions on", StringComparison.OrdinalIgnoreCase)) return "Transactions";
        if (c.Contains("Journal of", StringComparison.OrdinalIgnoreCase)) return "Journals";
        return "Preprints";
    }

    private static int ExtractYearFromCitation(string? citation)
    {
        if (string.IsNullOrEmpty(citation)) return 2026;
        var yearMatch = Regex.Match(citation, @"\((20\d{2})\)");
        return yearMatch.Success && int.TryParse(yearMatch.Groups[1].Value, out int yr) ? yr : 2026;
    }
}
