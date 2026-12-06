using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Runs the searches of a planned multivocal run and keeps its ledger (multivocal-ledger.json): the grey literature
// searches (MLR block D), every chosen search that is built, with every grey search string, and, for a plan with
// academic databases, the formal pool (block I-2, MultivocalSearcher.Formal.cs), both under the plan's stopping rule. One
// search asks for at most 100 hits, as the APIs return one page of at most 100. Each raw answer is saved as received in
// SourceResponses/ with its SHA-256; grey sources are de-duplicated by an address with no scheme, no "www.", no
// trailing slash and no fragment. The run goes from "Planned" through "Searching" to "Searched" and needs the run's
// edit key; a failed search leaves the run planned so it can be tried again, and one failing search does not stop the
// others, as the ledger says what failed. Searches that are not built yet are listed as skipped, so the ledger never
// implies they ran. Progress gets one short line per search.
//
// The ledger holds every search with its raw answer's fingerprint and the sources it found first, every source found
// with every search that found it, the searches that did not run and why, and the stopping rule as it was applied, in
// words, for the methods text. For the formal pool it marks the academic searches and sources, keeps each formal
// source's record as the database returned it, in the systematic review's shape, and lists the records not kept with
// their reason; a run planned with academic databases records the formal pool even when it is empty. Later steps add to
// it: the seed step of the formal pool, with one look-up per seed and its raw answers' files and fingerprints, and the
// run's reference-enrichment.json, attached when the ledger is loaded so the formal sources are cited as the enrichment
// completed them while the ledger keeps the database's record. Fields of the formal pool are null and left out of the
// file for a grey literature review or before their step ran.
public sealed class GreySearchLog
{
    public string Source { get; set; } = "";
    public string SearchString { get; set; } = "";
    public int Requested { get; set; }
    public int Returned { get; set; }

    public int New { get; set; }

    public string RawFile { get; set; } = "";
    public string RawSha256 { get; set; } = "";
    public DateTime SearchedUtc { get; set; }
    public string? Error { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Formal { get; set; }
}

public sealed class FoundGreySource
{
    public GreyRecord Record { get; set; } = null!;
    public List<string> FoundBy { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AcademicPaper? Paper { get; set; }

    [JsonIgnore]
    public bool IsFormal => Paper != null;
}

public sealed record SkippedSearch(string Source, string Reason);

public sealed class MultivocalLedger
{
    public Guid RunId { get; set; }
    public DateTime SearchedUtc { get; set; }

    public string StoppingApplied { get; set; } = "";
    public List<GreySearchLog> Searches { get; set; } = new();
    public List<FoundGreySource> Sources { get; set; } = new();
    public List<SkippedSearch> Skipped { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RemovedRecord>? FormalRemoved { get; set; }

    [JsonIgnore]
    public bool HasFormalPool => FormalRemoved != null;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SeedChainingRecord? SeedChaining { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<GreySearchLog>? SeedSearches { get; set; }

    [JsonIgnore]
    public ReferenceEnrichmentFile? References { get; set; }

    [JsonIgnore]
    public IEnumerable<FoundGreySource> GreyPool => Sources.Where(s => !s.IsFormal);

    [JsonIgnore]
    public IEnumerable<FoundGreySource> FormalPool => Sources.Where(s => s.IsFormal);
}

public sealed partial class MultivocalSearcher
{
    public const string LedgerFile = "multivocal-ledger.json";
    public const string StageSearching = "Searching";
    public const string StageSearched = "Searched";

    public const int MaxPerSearch = 100;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static ILogger _log => AppLog.For("AuBtechReviewAgent.MultivocalSearcher");

    private readonly RunStore _runs;
    private readonly MultivocalPlanner _planner;
    private readonly Func<string, IGreySource?> _sources;
    private readonly Func<string, IAcademicSource?>? _academic;

    public MultivocalSearcher(RunStore runs, MultivocalPlanner planner, Func<string, IGreySource?>? sources = null,
        Func<string, IAcademicSource?>? academic = null)
    {
        _runs = runs;
        _planner = planner;
        _sources = sources ?? (key => GreySourceCatalog.Create(key));
        _academic = academic;
    }

    internal async Task SaveLedgerAsync(Guid runId, MultivocalLedger ledger) =>
        await SafeFile.WriteAllTextAsync(Path.Join(_runs.FolderOf(runId), LedgerFile), JsonSerializer.Serialize(ledger, Json));

    public MultivocalLedger? LoadLedger(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), LedgerFile);
        if (!File.Exists(path)) return null;
        try
        {
            var ledger = JsonSerializer.Deserialize<MultivocalLedger>(File.ReadAllText(path), Json);
            if (ledger != null) ledger.References = ReferenceEnrichmentText.Load(_runs.FolderOf(runId));
            return ledger;
        }
        catch (JsonException) { return null; }
    }

    public async Task<MultivocalLedger> SearchAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can start its search.");
        var planned = _planner.Load(runId) ?? throw new InvalidOperationException("This run has no plan.");

        await Gate.WaitAsync();
        try
        {
            var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
            if (header.Stage != MultivocalPlanner.StagePlanned) throw new InvalidOperationException("This run has been searched already.");
            string folder = _runs.FolderOf(runId);
            await RunHeader.WriteAsync(folder, header with { Stage = StageSearching });

            var ledger = await RunSearchesAsync(runId, folder, planned.Plan, progress);

            await SafeFile.WriteAllTextAsync(Path.Join(folder, LedgerFile), JsonSerializer.Serialize(ledger, Json));
            await RunHeader.WriteAsync(folder, header with { Stage = StageSearched });
            return ledger;
        }
        catch
        {
            if (_runs.LoadHeader(runId) is { Stage: StageSearching } current)
                await RunHeader.WriteAsync(_runs.FolderOf(runId), current with { Stage = MultivocalPlanner.StagePlanned });
            throw;
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<MultivocalLedger> RunSearchesAsync(Guid runId, string folder, MultivocalPlan plan, IProgress<string>? progress)
    {
        var ledger = new MultivocalLedger { RunId = runId, SearchedUtc = DateTime.UtcNow };
        var strings = plan.EffectiveGreySearchStrings;
        int perSearch = plan.StoppingRule switch
        {
            "exhaustion" => MaxPerSearch,
            _ => Math.Min(plan.TopHits, MaxPerSearch),
        };
        ledger.StoppingApplied = plan.StoppingRule switch
        {
            "effort" when plan.TopHits > MaxPerSearch => $"Effort bounded: the top {MaxPerSearch} hits of each search string (the plan asked for {plan.TopHits}; each search returns one page of at most {MaxPerSearch}).",
            "effort" => $"Effort bounded: the top {perSearch} hits of each search string.",
            "saturation" => $"Theoretical saturation: the strings were searched in order, up to {perSearch} hits each{(plan.TopHits > MaxPerSearch ? $" (the plan asked for {plan.TopHits}; each search returns one page of at most {MaxPerSearch})" : "")}, and a search stopped taking further strings once a string added no new source.",
            _ => $"Evidence exhaustion, as far as the searches allow: every hit on the first page of each search, at most {MaxPerSearch}.",
        };

        var byAddress = new Dictionary<string, FoundGreySource>(StringComparer.OrdinalIgnoreCase);
        string rawFolder = Path.Join(folder, RunArchive.RawResponsesFolder);
        Directory.CreateDirectory(rawFolder);

        int searchesInAll = plan.GreySearches.Count * strings.Count, searchNumber = 0;
        foreach (string key in plan.GreySearches)
        {
            var source = _sources(key);
            if (source == null)
            {
                ledger.Skipped.Add(new SkippedSearch(key, MultivocalGuidelines.GreySearches.Any(s => s.Key == key)
                    ? "Not built yet."
                    : "No longer offered."));
                continue;
            }

            for (int i = 0; i < strings.Count; i++)
            {
                string text = strings[i];
                progress?.Report($"{++searchNumber} of {searchesInAll} searches · {source.Name}: \"{text}\"");
                var log = new GreySearchLog { Source = key, SearchString = text, Requested = perSearch, SearchedUtc = DateTime.UtcNow };
                ledger.Searches.Add(log);
                try
                {
                    var records = await source.SearchAsync(text, perSearch);
                    log.Returned = records.Count;
                    for (int r = 0; r < source.LastRawResponses.Count; r++)
                    {
                        string name = $"grey-{key}-{i + 1}{(r > 0 ? $"-{r + 1}" : "")}.json";
                        byte[] bytes = new UTF8Encoding(false).GetBytes(source.LastRawResponses[r]);
                        await File.WriteAllBytesAsync(Path.Join(rawFolder, name), bytes);
                        log.RawFile = $"{RunArchive.RawResponsesFolder}/{name}";
                        log.RawSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                    }
                    foreach (var record in records)
                    {
                        string address = AddressKey(record.Url);
                        string foundBy = $"{key}: {text}";
                        if (byAddress.TryGetValue(address, out var known))
                        {
                            if (!known.FoundBy.Contains(foundBy)) known.FoundBy.Add(foundBy);
                            continue;
                        }
                        var found = new FoundGreySource { Record = record, FoundBy = { foundBy } };
                        byAddress[address] = found;
                        ledger.Sources.Add(found);
                        log.New++;
                    }
                }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or JsonException)
                {
                    log.Error = $"{ex.GetType().Name}: {ex.Message.Replace('\r', ' ').Replace('\n', ' ')}";
                    _log.LogWarning("Run {RunId}: grey search {Source} failed: {Message}", runId, key, log.Error);
                }

                if (plan.StoppingRule == "saturation" && log.Error == null && log.New == 0) break;
            }
        }
        if (plan.UsesFormalPool) await SearchFormalPoolAsync(runId, rawFolder, plan, perSearch, ledger, byAddress, progress);
        return ledger;
    }

    public static string AddressKey(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url.Trim().ToLowerInvariant();
        string host = u.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        return $"{host}{u.AbsolutePath.TrimEnd('/')}{u.Query}".ToLowerInvariant();
    }
}
