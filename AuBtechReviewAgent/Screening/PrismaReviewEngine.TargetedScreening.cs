using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The rapid review's targeted second screening (decision 0021, step R3; Cochrane rapid review guidance R8-R9). Every
// record is screened once. A second, independent screening then runs for every record TargetedSecondScreening picks:
// every include, every unsure decision (low or medium confidence, or no abstract), every record with a strong
// instruction-like phrase, and a seeded audit sample of 20% of the decided records, at least 10. Cohen's kappa on the
// audit sample decides the rest: below RapidProfile.KappaForSingleScreening, every remaining record is screened a second
// time too. A disagreement is settled by the third reading, as in the systematic review. A failed second call leaves the
// record screened once and is counted. The outcomes are applied to the ledger in candidate order with the systematic
// review's ApplyOutcome, so the counters, flags and exclusion reasons mean the same; each ledger line then gets its
// SecondReason and AuditSample, and the run's TargetedScreeningRecord holds the draw and the audit's agreement table.
public partial class PrismaReviewEngine
{
    private async Task ScreenTargetedAsync(RunContext ctx, List<(AcademicPaper Paper, string SourceName)> candidates, string origin)
    {
        var record = ctx.State.TargetedScreening ??= new TargetedScreeningRecord
        {
            Seed = TargetedSecondScreening.SeedOf(ctx.RunId),
            KappaThreshold = RapidProfile.KappaForSingleScreening,
        };
        var outcomes = await InOrderAsync(ctx, candidates, c => ScreenOneAsync(ctx, c.Paper, c.SourceName, dual: false), "records screened once");
        var decided = Enumerable.Range(0, outcomes.Count).Where(i => outcomes[i].First != null).ToList();
        var audit = TargetedSecondScreening.AuditSample(record.Seed, decided.Select(i => outcomes[i].Paper.Id)).ToHashSet(StringComparer.Ordinal);

        var reasons = new Dictionary<int, string?>();
        var again = new List<int>();
        foreach (int i in decided)
        {
            var o = outcomes[i];
            reasons[i] = TargetedSecondScreening.TargetReason(o.First!, !string.IsNullOrWhiteSpace(o.Paper.Abstract), PromptSafety.AnyStrong(o.Flags));
            if (reasons[i] != null || audit.Contains(o.Paper.Id)) again.Add(i);
        }
        await SecondScreeningsAsync(ctx, outcomes, again, "second screenings");

        foreach (int i in again.Where(i => audit.Contains(outcomes[i].Paper.Id) && outcomes[i].Second != null))
            record.AddAuditPair(outcomes[i].First!.IsIncluded, outcomes[i].Second!.IsIncluded);
        bool everyTwice = TargetedSecondScreening.EveryRecordTwice(record.AuditKappa, record.KappaThreshold);
        if (everyTwice)
        {
            record.EveryRecordTwice = true;
            await SecondScreeningsAsync(ctx, outcomes, decided.Except(again).ToList(), "records screened twice after the audit");
        }

        record.Screened += decided.Count;
        foreach (int i in decided)
        {
            var o = outcomes[i];
            if (o.Second != null) record.ScreenedTwice++;
            if (reasons[i] == TargetedSecondScreening.Included) record.ForIncluded++;
            else if (reasons[i] == TargetedSecondScreening.Uncertain) record.ForUncertain++;
            else if (reasons[i] == TargetedSecondScreening.Flagged) record.ForFlagged++;
            if (audit.Contains(o.Paper.Id)) { record.Audit++; if (reasons[i] == null) record.AuditOnly++; }
        }
        record.SecondFailed += decided.Count(i => (everyTwice || again.Contains(i)) && outcomes[i].Second == null);

        for (int i = 0; i < outcomes.Count; i++)
        {
            ApplyOutcome(ctx, outcomes[i], origin);
            if (outcomes[i].First == null) continue;
            var screening = ctx.State.Phases.Screening;
            screening[^1] = screening[^1] with { SecondReason = reasons[i], AuditSample = audit.Contains(outcomes[i].Paper.Id) };
        }
        OnProgressUpdated?.Invoke(ctx.RunId, ctx.State.Stats);
        await SaveStateAsync(ctx.RunId, ctx.State);
    }

    private async Task SecondScreeningsAsync(RunContext ctx, List<ScreeningOutcome> outcomes, List<int> indexes, string noun)
    {
        if (indexes.Count == 0) return;
        var seconds = await InOrderAsync(ctx, indexes, i => SecondScreeningAsync(ctx, outcomes[i]), noun);
        for (int k = 0; k < indexes.Count; k++) outcomes[indexes[k]] = seconds[k];
    }

    private async Task<ScreeningOutcome> SecondScreeningAsync(RunContext ctx, ScreeningOutcome o)
    {
        try
        {
            Task<(ScreeningAnswer Answer, bool FromCache)> task;
            using (LlmStage.Begin("screening-second"))
                task = ScreenWithCacheAsync(ctx, o.Paper, secondScreener: true);
            var (second, hit) = await task;
            var third = second.IsIncluded == o.First!.IsIncluded ? null : await ThirdReadingAsync(ctx, o.Paper, o.First, second);
            return o with { Second = second, Third = third, CacheHits = o.CacheHits + (hit ? 1 : 0) };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning("Run {RunId}: the second screening failed for '{Title}': {Message}", ctx.RunId, o.Paper.Title, LogText.Sanitize(ex.Message));
            return o;
        }
    }

    private async Task<List<T>> InOrderAsync<TItem, T>(RunContext ctx, IReadOnlyList<TItem> items, Func<TItem, Task<T>> screen, string noun)
    {
        using var throttle = new SemaphoreSlim(Llm.ParallelismFor("screening"));
        var work = items.Select(async item =>
        {
            await throttle.WaitAsync();
            try { return await screen(item); }
            finally { throttle.Release(); }
        }).ToList();
        var results = new List<T>(work.Count);
        foreach (var task in work)
        {
            results.Add(await task);
            ReportProgress(ctx.RunId, ctx.State, RunProgress.Screening, (double)results.Count / work.Count, Of(results.Count, work.Count, noun));
        }
        return results;
    }
}
