using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Screens the sources of a searched multivocal run (MLR block E, G9-G10): every source once, and a second time,
// independently, when MultivocalSecondScreening picks it (included, unsure or flagged, or in the random audit sample),
// with the plan's criteria and the systematic review's answer format and second screener's steps
// (PrismaReviewEngine.ScreeningProcedure), and first steps that ask for positive evidence (FirstProcedure), so formal
// and grey sources get the same care. A source the two screenings disagree on is kept and flagged, as in the systematic
// review. The same title by the same producer under another address (an OpenAlex work with several DOIs, seen in a live
// run) is screened once, and the copies point to it. The run goes from "Searched" through "Screening" to "Screened" and
// needs the run's edit key; a run left at "Screening" by a stopped server can be screened again, with decisions already
// made from the cache, and a failed screening leaves the run searched so it can be tried again.
//
// Sources are screened in batches: the found sources are one, and the sources the seed step of the formal pool finds
// later are another, screened the same way. The first pass screens every source once; the pilot check then warns, on
// file and never as a stop, when more than half of a pool's first 30 found sources are included (the seed step's
// sources are not a pilot of the criteria). The second pass screens only the sources the rule picks, each pool's audit
// sample drawn from every source the first pass decided, whatever it decided. Kappa is over the audit sample only, for
// both pools and for each pool apart (G10, as the two pools are screened from different kinds of record); the targeted
// second screenings are reported apart, as counts. The second model is named only when it differs from the first
// (Llm:SecondScreenerModel, #792). A fast model (Llm:FastModel) can answer the "screening" and "screening-second"
// stages.
//
// The reviewer can confirm or change the model's decision on one source, with an optional note, as in the systematic
// review's human review step; the model's decision stays on file. This is possible only while the run is screened and
// its quality not yet scored, since the quality step uses the included sources. The grey prompt's version is part of
// the cache key: v2 targeted second screenings (no answer cached under the rule of two screenings each is reused), v3
// the first screening looks for positive evidence.
public sealed partial class MultivocalScreener
{
    public const string ScreeningFile = "multivocal-screening.json";
    public const string StageScreening = "Screening";
    public const string StageScreened = "Screened";

    public const string PromptVersion = "grey-screening-v3";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly ConcurrentDictionary<Guid, bool> Running = new();
    private static readonly SemaphoreSlim ReviewGate = new(1, 1);
    private static ILogger _log => AppLog.For("AuBtechReviewAgent.MultivocalScreener");

    private readonly RunStore _runs;
    private readonly MultivocalPlanner _planner;
    private readonly MultivocalSearcher _searcher;
    private readonly Func<IChatCompletionService> _chat;
    private readonly ReviewCache _cache;
    private readonly Func<string, string> _modelFor;
    private readonly int _parallelism;

    public MultivocalScreener(RunStore runs, MultivocalPlanner planner, MultivocalSearcher searcher, Func<IChatCompletionService> chat,
        ReviewCache? cache = null, string model = "", int parallelism = 4, Func<string, string>? modelFor = null)
    {
        _runs = runs;
        _planner = planner;
        _searcher = searcher;
        _chat = chat;
        _cache = cache ?? ReviewCache.Disabled;
        _modelFor = modelFor ?? (_ => model);
        _parallelism = Math.Max(1, parallelism);
    }

    public MultivocalScreeningFile? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), ScreeningFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<MultivocalScreeningFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    public async Task<GreyScreening> ReviewAsync(Guid runId, string? editKey, string address, bool include, string? note)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can change its decisions.");
        await ReviewGate.WaitAsync();
        try
        {
            if (_runs.LoadHeader(runId)?.Stage != StageScreened)
                throw new InvalidOperationException("Decisions can be changed only after screening and before the quality is scored.");
            var file = Load(runId) ?? throw new InvalidOperationException("This run has not been screened.");
            var entry = file.Sources.FirstOrDefault(s => s.Address == address) ?? throw new InvalidOperationException("This source was not screened in this run.");
            if (entry.Decision == "Duplicate") throw new InvalidOperationException("A duplicate follows the source it duplicates.");

            entry.ModelDecision ??= entry.Decision;
            entry.Decision = include ? "Included" : "Excluded";
            entry.ExclusionReason = include ? null : ExclusionReasons.ByReviewer;
            entry.Reviewed = true;
            entry.ReviewerNote = string.IsNullOrWhiteSpace(note) ? null : ReviewInputGuard.Normalize(note, singleLine: true);
            entry.ReviewedUtc = DateTime.UtcNow;
            await SafeFile.WriteAllTextAsync(Path.Join(_runs.FolderOf(runId), ScreeningFile), JsonSerializer.Serialize(file, Json));
            return entry;
        }
        finally
        {
            ReviewGate.Release();
        }
    }

    public static bool IsRunning(Guid runId) => Running.ContainsKey(runId);

    public async Task<MultivocalScreeningFile> ScreenAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can screen it.");
        var planned = _planner.Load(runId) ?? throw new InvalidOperationException("This run has no plan.");
        if (!planned.Plan.HasCriteria) throw new InvalidOperationException("This plan has no inclusion criteria, so its sources cannot be screened. Plan a new run.");
        var ledger = _searcher.LoadLedger(runId) ?? throw new InvalidOperationException("Search the run first.");
        if (!Running.TryAdd(runId, true)) throw new InvalidOperationException("This run is being screened already.");

        string folder = _runs.FolderOf(runId);
        try
        {
            var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
            if (header.Stage is not (MultivocalSearcher.StageSearched or StageScreening))
                throw new InvalidOperationException("This run has been screened already.");
            await RunHeader.WriteAsync(folder, header with { Stage = StageScreening });

            var file = await ScreenAllAsync(runId, planned.Plan, ledger, progress);

            await SafeFile.WriteAllTextAsync(Path.Join(folder, ScreeningFile), JsonSerializer.Serialize(file, Json));
            await RunHeader.WriteAsync(folder, header with { Stage = StageScreened });
            return file;
        }
        catch
        {
            if (_runs.LoadHeader(runId) is { Stage: StageScreening } current)
                await RunHeader.WriteAsync(folder, current with { Stage = MultivocalSearcher.StageSearched });
            throw;
        }
        finally
        {
            Running.TryRemove(runId, out _);
        }
    }

    private async Task<MultivocalScreeningFile> ScreenAllAsync(Guid runId, MultivocalPlan plan, MultivocalLedger ledger, IProgress<string>? progress)
    {
        var file = new MultivocalScreeningFile
        {
            RunId = runId,
            ScreenedUtc = DateTime.UtcNow,
            PromptVersion = PromptVersion,
            Model = _modelFor(FirstStage),
            InclusionCriteria = plan.InclusionCriteria,
            ExclusionCriteria = plan.ExclusionCriteria,
            FormalPromptVersion = plan.UsesFormalPool ? FormalPromptVersion : null,
        };

        var byTitle = new Dictionary<string, string>(StringComparer.Ordinal);
        var toScreen = new List<(int Index, GreyRecord Record)>();
        file.AuditSeed = MultivocalSecondScreening.SeedOf(runId);
        file.AuditShare = MultivocalSecondScreening.AuditShare;
        file.AuditMinimum = MultivocalSecondScreening.AuditMinimum;
        foreach (var found in ledger.Sources)
        {
            var r = found.Record;
            var entry = new GreyScreening { Address = MultivocalSearcher.AddressKey(r.Url), Title = r.Title, Url = r.Url, Formal = found.IsFormal };
            string title = SameSourceKey(r);
            if (title.Length > 0 && byTitle.TryGetValue(title, out var first))
            {
                entry.Decision = "Duplicate";
                entry.DuplicateOf = first;
                entry.Reasoning = r.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= DistinctTitleWords
                    ? "The same title was found under another address; that source was screened."
                    : "The same title by the same producer was found under another address; that source was screened.";
            }
            else
            {
                if (title.Length > 0) byTitle[title] = entry.Address;
                toScreen.Add((file.Sources.Count, r));
            }
            file.Sources.Add(entry);
        }

        var chat = _chat();
        await ScreenBatchAsync(plan, file, toScreen, chat, progress);
        await ChainFromSeedsAsync(runId, plan, ledger, file, byTitle, chat, progress);

        var sample = file.Sources.Where(s => s.AuditSample && s.Decision != "Error").ToList();
        file.Kappa = MultivocalSecondScreening.Kappa(sample);
        string secondModel = _modelFor(SecondStage).Trim();
        if (file.Sources.Any(s => s.Second != null) && MethodsSectionWriter.TwoScreeningModels(file.Model, secondModel)) file.SecondModel = secondModel;
        string temperature = RecordingChatCompletionService.TemperatureText(chat, FirstStage, SecondStage);
        if (temperature != MethodsSectionWriter.ZeroTemperature) file.Temperature = temperature;
        if (plan.UsesFormalPool)
        {
            file.KappaGrey = MultivocalSecondScreening.Kappa(sample.Where(s => !s.Formal));
            file.KappaFormal = MultivocalSecondScreening.Kappa(sample.Where(s => s.Formal));
        }
        return file;
    }

    private async Task ScreenBatchAsync(MultivocalPlan plan, MultivocalScreeningFile file, List<(int Index, GreyRecord Record)> toScreen,
        IChatCompletionService chat, IProgress<string>? progress, bool pilot = true)
    {
        var firsts = await InParallelAsync(toScreen, item => ScreenFirstAsync(chat, plan, item.Record), (i, n) => progress?.Report($"{i} of {n} sources screened"));

        var decided = toScreen.Select((item, i) => (item, first: firsts[i])).Where(x => x.first.Answer != null).ToList();
        foreach (bool formal in new[] { false, true })
            if (pilot && MultivocalPilotCheck.Warning(decided.Where(x => file.Sources[x.item.Index].Formal == formal).Select(x => x.first.Answer!.IsIncluded), formal) is { } warning)
                (file.Warnings ??= new()).Add(warning);

        var audit = new HashSet<string>(StringComparer.Ordinal);
        foreach (bool formal in new[] { false, true })
            audit.UnionWith(MultivocalSecondScreening.AuditSample(file.AuditSeed ?? MultivocalSecondScreening.SeedOf(file.RunId),
                decided.Where(x => file.Sources[x.item.Index].Formal == formal).Select(x => file.Sources[x.item.Index].Address)));
        var again = new List<(int Index, GreyRecord Record)>();
        foreach (var (item, first) in decided)
        {
            var entry = file.Sources[item.Index];
            entry.SecondReason = MultivocalSecondScreening.TargetReason(first.Answer!, item.Record.Summary.Length > 0, PromptSafety.AnyStrong(first.Flags));
            entry.AuditSample = audit.Contains(entry.Address);
            if (entry.SecondReason != null || entry.AuditSample) again.Add(item);
        }
        var seconds = await InParallelAsync(again, item => ScreenSecondAsync(chat, plan, item.Record), (i, n) => progress?.Report($"{i} of {n} second screenings"));
        var secondOf = again.Select((item, i) => (item.Index, seconds[i])).ToDictionary(x => x.Index, x => x.Item2);

        for (int i = 0; i < toScreen.Count; i++)
        {
            var (index, record) = toScreen[i];
            Apply(file.Sources[index], firsts[i], secondOf.TryGetValue(index, out var second) ? second : null, record);
        }
    }

    private async Task<List<T>> InParallelAsync<T>(List<(int Index, GreyRecord Record)> items, Func<(int Index, GreyRecord Record), Task<T>> screen, Action<int, int> report)
    {
        using var throttle = new SemaphoreSlim(_parallelism);
        var work = items.Select(async item =>
        {
            await throttle.WaitAsync();
            try { return await screen(item); }
            finally { throttle.Release(); }
        }).ToList();
        var results = new List<T>();
        for (int i = 0; i < work.Count; i++)
        {
            results.Add(await work[i]);
            report(i + 1, work.Count);
        }
        return results;
    }
}
