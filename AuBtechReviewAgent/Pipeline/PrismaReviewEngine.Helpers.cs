using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Small helpers of the engine: which databases can be queried with the server's keys plus the caller's own (the
// dashboard greys out a source without a key), the gateway for a SourceCatalog key (or the test hook's fake; arXiv may be
// limited to categories), and a gateway with the server's own keys for another module's search, such as the multivocal
// review's formal pool. A caller's key always wins over the server's. The server's Elsevier and IEEE keys are used only
// for a caller with ServerSourceKeys (the developer token); everyone else, and another module's search, needs their own
// (decision 2026-12-09), so Scopus and IEEE Xplore are never searched on the server's licence for an ordinary user. A run's sources are given its publication years,
// so each database is asked for those years only (issue #1114); another module's search gets none. SourceLabel names
// an included record found by citation chaining as such, not by the database whose id it carries (#1163). Titles and
// the source of a paper id are in PaperTitle and PaperSource.
//
// The model a call uses (#1366): Llm is the server's settings (Llm section) unless the code runs inside a run, an edit or
// a re-check on a caller's key for another provider (ModelChoice); UseModel then sets that provider's settings for the
// rest of the calling async method and everything it awaits, through an AsyncLocal, so every stage reads the run's own
// model names without passing them along. It is restored when that method returns, so it never leaks to another run.
// ServerModelKeys are the server's keys for providers other than its default, by provider name, used only on
// developer-token runs. A caller's model key is only sent to the provider it was given for.
public partial class PrismaReviewEngine
{
    private readonly LlmOptions _serverLlm = new();
    private readonly System.Threading.AsyncLocal<LlmOptions?> _runLlm = new();

    public LlmOptions Llm { get => _runLlm.Value ?? _serverLlm; init => _serverLlm = value; }

    public LlmOptions ServerLlm => _serverLlm;

    public IReadOnlyDictionary<string, string> ServerModelKeys { get; init; } = new Dictionary<string, string>();

    public ModelChoice ChooseModel(UserApiKeys? userKeys) => ModelChoice.For(_serverLlm, _globalMistralKey, ServerModelKeys, userKeys);

    private void UseModel(ModelChoice model) => _runLlm.Value = ReferenceEquals(model.Options, _serverLlm) ? null : model.Options;

    private string UseModelOrServer(UserApiKeys? userKeys)
    {
        var model = ChooseModel(userKeys);
        if (model.Refused) model = new ModelChoice(_serverLlm, _globalMistralKey);
        UseModel(model);
        return model.Key;
    }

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

    private (string Model, string Elsevier, string? Ieee, string? Scholar) ResolveKeys(UserApiKeys? userKeys) => (
        ChooseModel(userKeys).Key,
        !string.IsNullOrWhiteSpace(userKeys?.ElsevierApiKey) ? userKeys.ElsevierApiKey : userKeys?.ServerSourceKeys == true ? _globalElsevierKey : "",
        !string.IsNullOrWhiteSpace(userKeys?.IeeeApiKey) ? userKeys.IeeeApiKey : userKeys?.ServerSourceKeys == true ? _globalIeeeKey : null,
        !string.IsNullOrWhiteSpace(userKeys?.ScholarApiKey) ? userKeys.ScholarApiKey : _globalScholarKey);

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
