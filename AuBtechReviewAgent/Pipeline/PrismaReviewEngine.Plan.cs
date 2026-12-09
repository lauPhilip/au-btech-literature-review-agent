using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// What a run decides before it searches anything, in one place so that the dry run (ReviewApi.Plan) and a real start
// cannot drift apart: which databases a request names (none named means all; known ones only, once each, in the order
// asked), which keys they use, and the text of protocol.md. The protocol holds the request as ReviewInputGuard cleaned
// it, the databases searched and the phrases the guard flagged, and never the caller's keys. A database's key is named
// and never shown: "your key", "server key", "no key needed", or "no key" for one that needs a key and has none; the
// choice is the one ResolveKeys makes. The protocol names the model of the provider the caller's key is for (ModelChoice).
public partial class PrismaReviewEngine
{
    internal static List<string> SelectedSourceKeys(ReviewRequest request) =>
        (request.SelectedSources == null || request.SelectedSources.Count == 0 ? SourceCatalog.AllKeys : request.SelectedSources)
            .Select(k => SourceCatalog.Find(k)?.Key)
            .Where(k => k != null)
            .Select(k => k!)
            .Distinct()
            .ToList();

    internal string ProtocolFor(Guid runId, ReviewRequest request, IReadOnlyList<string> searchedSourceKeys, DateTime createdUtc, IReadOnlyList<string>? inputFlags)
    {
        var llm = ChooseModel(request.UserKeys) is { Refused: false } model ? model.Options : _serverLlm;
        return ProtocolWriter.Write(runId, request with { UserKeys = null }, searchedSourceKeys.Select(SourceCatalog.DisplayNameFor).ToList(),
            llm.DisplayNameFor("screening"), _runsOptions, createdUtc, inputFlags,
            Math.Clamp(OpenSources.SeedStudies, 0, 50), Math.Clamp(OpenSources.SeedChainingPerDirection, 1, CitationSeeds.PoolPerDirection),
            llm.DisplayNameFor(LlmOptions.SecondScreeningStage), llm.PlannedTemperature);
    }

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
