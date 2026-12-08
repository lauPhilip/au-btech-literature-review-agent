using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The search stage: search strings, querying the sources and the checks before screening.
// The search strings follow a STORM-style multi-perspective search; strings the reviewer approved on the form are used as
// they are, and the extra strings are added to protocol.md as a dated amendment. The run's fingerprint is the start of
// protocol.md's SHA-256, which the methods give and a reader can check (issue #573).
// Strings run in rounds: each round asks every source still below its cap, all at once, and the answers are processed in
// source order so duplicate decisions and the ledger do not depend on which source answered first. Duplicates and records
// outside the year range do not use up the cap (issue #562); a round asks for what a source still needs, shared over the
// strings left, and a source still short after the last string gets one top-up pass with larger limits (issue #681). A
// string a source refused is not topped up, the same hits again are not counted twice, and a top-up counts with its first
// search in the saturation check. Once every source has filled its cap, the remaining strings are not run at all.
// CitationGraphFactory is a test hook for the citation index (default: OpenAlex).
// Rules: every identified record lands in exactly one bucket (duplicate, outside the years, over the cap, or candidate),
// so the PRISMA 2020 flow diagram adds up, and every removal goes to the ledger with its reason; a record with no year is
// kept. Every raw answer used is saved in SourceResponses/ with its SHA-256, under a name of its own: the source, the string, the round
// (from the second search of a string on, "-round2") and the page, so no answer overwrites another (issue #1176). The search cache key gains the source's scope
// only when there is one; a cached entry without its raw answer predates #469 and is searched again. Before screening,
// a record with no abstract (a Scopus record, #1170) gets the abstract of another source's copy with the same DOI, and
// the ledger names that source (AbstractCopies); one still without is looked up by its DOI in the citation index
// (AbstractLookup, #1300), which a test run with its own sources uses only when it sets CitationGraphFactory.
// The search for earlier reviews (PriorReviewSearch, #1025) runs beside the screening; the reviews it keeps are
// background on file in the state, never candidates. Each search log keeps the total matches the database's first
// answer named (SearchTotals, #1027).
public partial class PrismaReviewEngine
{
    public Func<ICitationGraph>? CitationGraphFactory { get; init; }

    public const string RawResponsesFolder = RunArchive.RawResponsesFolder;
    public const string OriginDatabase = "database search";
    public const string OriginCitations = "citation chaining";

    private sealed class SearchCacheEntry
    {
        public List<AcademicPaper> Papers { get; set; } = new();
        public List<string> Raw { get; set; } = new();
    }

    private sealed record SearchPass(PlatformSearchLog Log, List<AcademicPaper> Papers, int StringIndex);

    private async Task SearchAndScreenAsync(RunContext ctx, int yearFrom, int yearTo)
    {
        var request = ctx.Request;
        var reviewState = ctx.State;
        int maxResults = request.MaxResultsPerSource;

        List<string> searchPerspectives;
        ReportProgress(ctx.RunId, reviewState, RunProgress.Search, 0, "Preparing search strings");
        if (request.SearchStrings != null)
        {
            searchPerspectives = WithPrimaryQuery(request.Query, request.SearchStrings);
            reviewState.SearchStringsReviewed = true;
        }
        else
        {
            using (LlmStage.Begin("search-perspectives"))
                searchPerspectives = await GenerateSearchPerspectivesAsync(ctx.Chat, request.Query, request.Objective, request.Inclusion);
        }
        reviewState.SearchPerspectives = searchPerspectives;
        reviewState.ProtocolHash = reviewState.ProtocolSha256 is { Length: >= 16 } sha
            ? sha[..16]
            : MethodsSectionWriter.ComputeProtocolHash(request.Query, request.Objective, request.Inclusion, request.Exclusion,
                searchPerspectives, reviewState.SelectedSources, maxResults, request.PeerReviewOnly);
        try
        {
            await File.AppendAllTextAsync(Path.Join(ctx.Workspace, "protocol.md"), ProtocolWriter.Amendment(searchPerspectives, DateTime.UtcNow, reviewState.SearchStringsReviewed, request.Query));
        }
        catch (Exception ex) { _log.LogWarning("Run {RunId}: protocol amendment not written: {Message}", ctx.RunId, ex.Message); }
        await SaveStateAsync(ctx.RunId, reviewState);
        ctx.SearchPassesTotal = Math.Max(1, ctx.Sources.Count * searchPerspectives.Count);
        ReportProgress(ctx.RunId, reviewState, RunProgress.Search, 0.05, $"Searching {ctx.Sources.Count} source(s) with {searchPerspectives.Count} search string(s)");

        var kept = new int[ctx.Sources.Count];
        var passesBySource = ctx.Sources.Select(_ => new List<SearchPass>()).ToArray();
        var candidatesBySource = ctx.Sources.Select(_ => new List<(AcademicPaper Paper, string SourceName)>()).ToArray();
        var returned = ctx.Sources.Select(_ => new Dictionary<int, HashSet<string>>()).ToArray();
        var asked = ctx.Sources.Select(_ => new Dictionary<int, int>()).ToArray();

        async Task RunRoundAsync(int p, List<int> open, Func<int, int> limitOf)
        {
            string query = searchPerspectives[p];
            var limits = open.ToDictionary(s => s, limitOf);
            var round = open.ToDictionary(s => s, s => 1 + passesBySource[s].Count(x => x.StringIndex == p));
            var answers = await Task.WhenAll(open.Select(s => FetchPassAsync(ctx, ctx.Sources[s], s, query, p, limits[s], round[s])));
            for (int i = 0; i < open.Count; i++)
            {
                int s = open[i];
                var pass = answers[i];
                asked[s][p] = limits[s];
                if (!returned[s].TryGetValue(p, out var already)) returned[s][p] = already = new HashSet<string>(StringComparer.Ordinal);
                string KeyOf(AcademicPaper paper) => string.IsNullOrEmpty(paper.Id) ? "title:" + paper.Title : paper.Id;
                var fresh = pass.Papers.Where(paper => !already.Contains(KeyOf(paper))).ToList();
                already.UnionWith(pass.Papers.Select(KeyOf));
                pass = pass with { Papers = fresh };
                pass.Log.PapersFound = fresh.Count;
                passesBySource[s].Add(pass);
                reviewState.Stats.TotalIdentified += fresh.Count;

                foreach (var candidate in fresh)
                {
                    ctx.AbstractCopies.Remember(candidate, ctx.Sources[s].SourceName);
                    if (!Admit(ctx, candidate, ctx.Sources[s].SourceName, query, yearFrom, yearTo, capReached: kept[s] >= maxResults, allowSwap: true)) continue;
                    kept[s]++;
                    candidatesBySource[s].Add((candidate, ctx.Sources[s].SourceName));
                }
            }
        }

        for (int p = 0; p < searchPerspectives.Count; p++)
        {
            var open = Enumerable.Range(0, ctx.Sources.Count).Where(s => kept[s] < maxResults).ToList();
            if (open.Count == 0) break;
            int stringsLeft = searchPerspectives.Count - p;
            await RunRoundAsync(p, open, s => SearchLimits.Round(maxResults, kept[s], stringsLeft));
        }

        bool Completed(int s, int p) => passesBySource[s].Any(x => x.StringIndex == p && x.Log.Status.StartsWith("Completed", StringComparison.Ordinal));

        for (int p = 0; p < searchPerspectives.Count; p++)
        {
            var open = Enumerable.Range(0, ctx.Sources.Count).Where(s => kept[s] < maxResults && Completed(s, p)).ToList();
            if (open.Count == 0) continue;
            Interlocked.Add(ref ctx.SearchPassesTotal, open.Count);
            await RunRoundAsync(p, open, s => SearchLimits.TopUp(asked[s][p], maxResults, kept[s]));
        }

        var fetches = passesBySource;
        foreach (var pass in fetches.SelectMany(f => f))
        {
            reviewState.SearchLogs.Add(pass.Log);
            if (pass.Log.FromCache) reviewState.Stats.CacheHits++;
        }
        var candidates = candidatesBySource.SelectMany(c => c).Select(c => KeptCopy(ctx, c)).ToList();
        reviewState.SearchStringYields = SearchSaturation.Compute(searchPerspectives,
            fetches.SelectMany(f => f.GroupBy(pass => pass.StringIndex))
                .Select<IGrouping<int, SearchPass>, (int, IReadOnlyList<AcademicPaper>)>(g => (g.Key, g.SelectMany(pass => pass.Papers).ToList())),
            fetches.SelectMany(f => f.GroupBy(pass => pass.StringIndex))
                .Where(g => g.All(pass => !pass.Log.Status.StartsWith("Completed", StringComparison.Ordinal))).Select(g => g.Key));
        OnProgressUpdated?.Invoke(ctx.RunId, reviewState.Stats);
        await SaveStateAsync(ctx.RunId, reviewState);

        var fills = new List<AbstractFillRecord>();
        candidates = ctx.AbstractCopies.Fill(candidates, fills);
        if (CitationIndex() is { } index)
            candidates = await AbstractLookup.FillAsync(candidates, index, fills);
        if (fills.Count > 0) reviewState.AbstractFills = fills;
        var priorReviews = PriorReviewsAsync(ctx, yearTo);
        await ScreenCandidatesAsync(ctx, candidates, OriginDatabase);
        if (await priorReviews is { } found) reviewState.PriorReviews = found.Kept.ToList();
    }

    private ICitationGraph? CitationIndex() => CitationGraphFactory?.Invoke() ?? (SourceFactory == null ? new OpenAlexSource(OpenSources.ContactEmail, OpenSources.OpenAlexApiKey) : null);

    private async Task<PriorReviewFile?> PriorReviewsAsync(RunContext ctx, int yearTo)
    {
        if (CitationIndex() is not { } index) return null;
        try { return await PriorReviewSearch.RunAsync(ctx.Chat, index, ctx.Request.Query, ctx.Request.ResearchQuestions, yearTo, ctx.Workspace); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning("Run {RunId}: the search for earlier reviews failed: {Message}", ctx.RunId, LogText.Sanitize(ex.Message));
            return null;
        }
    }

    private async Task<SearchPass> FetchPassAsync(RunContext ctx, IAcademicSource source, int sourceIndex, string query, int p, int perPerspectiveCap, int round)
    {
        var log = new PlatformSearchLog
        {
            SourceName = source.SourceName,
            Timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
            Status = "Running",
            QueryUsed = query,
            YearsSent = source.Years.Active,
        };
        string subject = LiveActivity.SearchSubjectOf(source.SourceName, query);
        int before = Volatile.Read(ref ctx.SearchPassesDone);
        ReportProgress(ctx.RunId, ctx.State, RunProgress.Search, 0.05 + 0.95 * before / Math.Max(1, ctx.SearchPassesTotal), Of(before, ctx.SearchPassesTotal, "searches"), subject);

        List<AcademicPaper> papers = new();
        List<string> raw = new();
        string cacheKey = source.SearchScope is { Length: > 0 } scope
            ? ReviewCache.Key("search-v1", source.SourceName, query, perPerspectiveCap.ToString(), scope)
            : ReviewCache.Key("search-v1", source.SourceName, query, perPerspectiveCap.ToString());
        try
        {
            if (Cache.TryGet<SearchCacheEntry>("search", cacheKey, out var cached) && cached != null && (cached.Raw.Count > 0 || cached.Papers.Count == 0))
            {
                papers = cached.Papers;
                raw = cached.Raw;
                log.FromCache = true;
            }
            else
            {
                papers = await source.FetchPapersAsync(query, maxResults: perPerspectiveCap);
                raw = source.LastRawResponses.ToList();
                Cache.Set("search", cacheKey, new SearchCacheEntry { Papers = papers, Raw = raw });
            }
            log.Status = "Completed Successfully";
            log.PapersFound = papers.Count;
            log.TotalHits = raw.Count > 0 ? SearchTotals.From(raw[0]) : null;
        }
        catch (Exception ex)
        {
            log.Status = "Faulted / Refused Connection";
            log.ErrorMessage = LogText.Sanitize(ex.Message);
            _log.LogWarning("Run {RunId}: {Source} failed on \"{Query}\": {Message}", ctx.RunId, source.SourceName, query, log.ErrorMessage);
        }

        SaveRawResponses(ctx, log, raw, $"{sourceIndex + 1:00}-{Slug(source.SourceName)}-q{p + 1}{(round > 1 ? $"-round{round}" : "")}");
        int searched = Interlocked.Increment(ref ctx.SearchPassesDone);
        ReportProgress(ctx.RunId, ctx.State, RunProgress.Search, 0.05 + 0.95 * searched / ctx.SearchPassesTotal, Of(searched, ctx.SearchPassesTotal, "searches"), subject);
        return new SearchPass(log, papers, p);
    }

    private void SaveRawResponses(RunContext ctx, PlatformSearchLog log, IReadOnlyList<string> raw, string baseName)
    {
        if (raw.Count == 0) return;
        try
        {
            string folder = Path.Join(ctx.Workspace, RawResponsesFolder);
            Directory.CreateDirectory(folder);
            var names = new List<string>();
            var hashes = new List<string>();
            for (int i = 0; i < raw.Count; i++)
            {
                string ext = raw[i].TrimStart().StartsWith('<') ? ".xml" : ".json";
                string name = baseName + (raw.Count > 1 ? $"-{i + 1}" : "") + ext;
                byte[] bytes = new UTF8Encoding(false).GetBytes(raw[i]);
                File.WriteAllBytes(Path.Join(folder, name), bytes);
                names.Add($"{RawResponsesFolder}/{name}");
                hashes.Add(RunManifest.Sha256(bytes));
            }
            log.RawResponseFile = string.Join("; ", names);
            log.RawResponseSha256 = string.Join("; ", hashes);
        }
        catch (Exception ex)
        {
            _log.LogWarning("Run {RunId}: raw response not saved: {Message}", ctx.RunId, ex.Message);
        }
    }

    private static string Slug(string name) => Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
}
