using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Small helpers of the engine: which databases can be queried with the server's keys plus the caller's own (the
// dashboard greys out a source without a key), the gateway for a SourceCatalog key (or the test hook's fake; arXiv may be
// limited to categories), and a gateway with the server's own keys for another module's search, such as the multivocal
// review's formal pool. A caller's key always wins over the server's. Error messages go to logs and ledgers on one line,
// so a crafted value cannot add fake lines (log forging), and with anything that looks like a key redacted. Titles are
// normalised (lower case, no punctuation) and DOIs reduced to the bare "10.x/y" form for duplicate detection. A paper's
// chart category and platform come from the prefix of its source id; SCHOLAR_ and RG_ ids are from runs made before
// OpenAlex.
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

    private IAcademicSource CreateSource(string key, string elsevier, string? ieee, string? scholar, IReadOnlyList<string>? arxivCategories = null) =>
        SourceFactory?.Invoke(key) ?? key switch
        {
            "arxiv" => new ArxivSource(categories: arxivCategories),
            "scopus" => new ElsevierSource(elsevier),
            "ieee" => new IeeeXploreSource(ieee!),
            "openalex" => new OpenAlexSource(OpenSources.ContactEmail, OpenSources.OpenAlexApiKey),
            "semanticscholar" => new SemanticScholarSource(scholar ?? OpenSources.SemanticScholarApiKey),
            "crossref" => new CrossrefSource(OpenSources.ContactEmail),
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

    public static string SanitizeLogMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return string.Empty;
        string oneLine = message.Replace("\r", " ").Replace("\n", " ");
        return Regex.Replace(oneLine, @"([a-zA-Z0-9]{24,64})", "[REDACTED_API_CREDENTIAL]");
    }

    public static string NormalizeTitle(string? title) =>
        Regex.Replace(Regex.Replace((title ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", " "), @"\s+", " ").Trim();

    public static string? NormalizeDoi(string? doi)
    {
        if (string.IsNullOrWhiteSpace(doi)) return null;
        string d = Regex.Replace(doi.Trim(), @"^(https?://(dx\.)?doi\.org/|doi:)", "", RegexOptions.IgnoreCase).ToLowerInvariant();
        return Regex.IsMatch(d, @"^10\.\d{4,9}/\S+$") ? d : null;
    }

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
