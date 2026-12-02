using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// What a run decides before it searches anything, in one place so that the dry run (ReviewApi.Plan) and a real start
// cannot drift apart: which databases a request names, which keys they use, and the text of protocol.md.
public partial class PrismaReviewEngine
{
    /// <summary>The databases a request names (none named: all), known ones only, once each, in the order asked.</summary>
    internal static List<string> SelectedSourceKeys(ReviewRequest request) =>
        (request.SelectedSources == null || request.SelectedSources.Count == 0 ? SourceCatalog.AllKeys : request.SelectedSources)
            .Select(k => SourceCatalog.Find(k)?.Key)
            .Where(k => k != null)
            .Select(k => k!)
            .Distinct()
            .ToList();

    /// <summary>
    /// The text of protocol.md as the engine writes it before the search: the request cleaned by <see cref="ReviewInputGuard"/>,
    /// the keys of the databases that are searched, and the phrases the guard flagged. The caller's keys are never part of it.
    /// </summary>
    internal string ProtocolFor(Guid runId, ReviewRequest request, IReadOnlyList<string> searchedSourceKeys, DateTime createdUtc, IReadOnlyList<string>? inputFlags) =>
        ProtocolWriter.Write(runId, request with { UserKeys = null }, searchedSourceKeys.Select(SourceCatalog.DisplayNameFor).ToList(),
            Llm.DisplayNameFor("screening"), _runsOptions, createdUtc, inputFlags,
            Math.Clamp(OpenSources.SeedStudies, 0, 50), Math.Clamp(OpenSources.SeedChainingPerDirection, 1, CitationSeeds.PoolPerDirection),
            Llm.DisplayNameFor(LlmOptions.SecondScreeningStage));

    /// <summary>
    /// Which key a database would use, named and never shown: "your key" (the caller's), "server key", or "no key needed".
    /// A database that needs a key and has none is "no key". The choice is the one <see cref="ResolveKeys"/> makes.
    /// </summary>
    public string KeyUsedFor(SourceOption source, UserApiKeys? userKeys)
    {
        var resolved = ResolveKeys(userKeys);
        (string? Own, string? Used, bool Needed) = source.Key switch
        {
            "scopus" => (userKeys?.ElsevierApiKey, resolved.Elsevier, true),
            "ieee" => (userKeys?.IeeeApiKey, resolved.Ieee, true),
            "semanticscholar" => (userKeys?.ScholarApiKey, resolved.Scholar ?? OpenSources.SemanticScholarApiKey, false),
            "openalex" => (null, OpenSources.OpenAlexApiKey, false),
            _ => (null, null, false),
        };
        if (!string.IsNullOrWhiteSpace(Own) && SourceCatalog.IsUsableKey(Used)) return "your key";
        if (SourceCatalog.IsUsableKey(Used)) return "server key";
        return Needed ? "no key" : "no key needed";
    }
}
