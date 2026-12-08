using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The screening stage: the peer-review filter and the (dual) screening of each record. Records are screened several at
// a time (Llm:FastParallelism with a fast model, else Llm:QualityParallelism), but the results are applied to the ledger
// strictly in candidate order, so the ledger and counters come out the same on every run. The two screenings are
// independent (different prompts, separate cache keys) and run at the same time. A decision is cached by prompt version,
// prompt fingerprint, screener, model and record, and is never reused under another model or an edited prompt; the
// screener first checks the record's subject (#962). A failed model call is logged as not screened and counted, never
// dropped. Every injection hit is logged, but only a strong one marks the decision uncertain (#472). A disagreement is
// settled by a third reading against the criteria (ThirdReading.cs, #1138) and flagged for a person; if the reading
// fails, the record is kept, as a disagreement was before, and the ledger says so. A record without an abstract was
// judged on its title alone, so its decision is low-confidence. Cohen's kappa is computed once all records are screened.
public partial class PrismaReviewEngine
{
    private sealed record ScreeningOutcome(
        AcademicPaper Paper,
        string SourceName,
        bool FailedPeerReview,
        ScreeningAnswer? First,
        ScreeningAnswer? Second,
        int CacheHits,
        IReadOnlyList<string> Flags,
        string? Error,
        ThirdReadingAnswer? Third = null,
        bool ThirdTried = false);

    private async Task ScreenCandidatesAsync(RunContext ctx, List<(AcademicPaper Paper, string SourceName)> candidates, string origin)
    {
        if (candidates.Count == 0) return;
        foreach (var (paper, _) in candidates) ctx.Papers[paper.Id] = paper;

        using var throttle = new SemaphoreSlim(Llm.ParallelismFor("screening"));
        var work = candidates.Select(async c =>
        {
            await throttle.WaitAsync();
            try { return await ScreenOneAsync(ctx, c.Paper, c.SourceName); }
            finally { throttle.Release(); }
        }).ToList();

        bool chaining = origin != OriginDatabase;
        int applied = 0;
        foreach (var task in work)
        {
            var outcome = await task;
            ApplyOutcome(ctx, outcome, origin);
            applied++;
            ReportProgress(ctx.RunId, ctx.State, chaining ? RunProgress.Chaining : RunProgress.Screening,
                chaining ? 0.3 + 0.7 * applied / work.Count : (double)applied / work.Count, Of(applied, work.Count, "records screened"));
            OnProgressUpdated?.Invoke(ctx.RunId, ctx.State.Stats);
            await SaveStateAsync(ctx.RunId, ctx.State);
        }
    }

    private async Task<ScreeningOutcome> ScreenOneAsync(RunContext ctx, AcademicPaper paper, string sourceName)
    {
        var flags = PromptSafety.Scan(paper.Title, paper.Abstract, paper.JournalSource);
        try
        {
            if (ctx.State.PeerReviewOnlyToggle)
            {
                bool peerReviewed;
                using (LlmStage.Begin("peer-review-filter"))
                    peerReviewed = await IsPeerReviewedAsync(ctx.Chat, sourceName, paper);
                if (!peerReviewed) return new ScreeningOutcome(paper, sourceName, true, null, null, 0, flags, null);
            }

            Task<(ScreeningAnswer Answer, bool FromCache)> firstTask;
            Task<(ScreeningAnswer Answer, bool FromCache)>? secondTask = null;
            using (LlmStage.Begin("screening"))
                firstTask = ScreenWithCacheAsync(ctx, paper, secondScreener: false);
            if (ctx.Request.DualScreening)
                using (LlmStage.Begin("screening-second"))
                    secondTask = ScreenWithCacheAsync(ctx, paper, secondScreener: true);

            if (secondTask == null)
            {
                var (only, onlyHit) = await firstTask;
                return new ScreeningOutcome(paper, sourceName, false, only, null, onlyHit ? 1 : 0, flags, null);
            }
            await Task.WhenAll(firstTask, secondTask);
            var (first, firstHit) = await firstTask;
            var (second, secondHit) = await secondTask;
            int hits = (firstHit ? 1 : 0) + (secondHit ? 1 : 0);
            if (first.IsIncluded == second.IsIncluded) return new ScreeningOutcome(paper, sourceName, false, first, second, hits, flags, null);
            var (third, thirdHit) = await ThirdReadingAsync(ctx, paper, first, second);
            return new ScreeningOutcome(paper, sourceName, false, first, second, hits + (thirdHit ? 1 : 0), flags, null, third, true);
        }
        catch (Exception ex)
        {
            _log.LogWarning("Run {RunId}: screening failed for '{Title}': {Message}", ctx.RunId, paper.Title, LogText.Sanitize(ex.Message));
            return new ScreeningOutcome(paper, sourceName, false, null, null, 0, flags, LogText.Sanitize(ex.Message));
        }
    }

    private async Task<(ScreeningAnswer Answer, bool FromCache)> ScreenWithCacheAsync(RunContext ctx, AcademicPaper paper, bool secondScreener)
    {
        var r = ctx.Request;
        string subject = SubjectCheck.ReviewSubject(r.ResearchQuestions, r.Query);
        string key = ReviewCache.Key(ScreeningPromptVersion, ScreeningTemplateSha256(secondScreener), secondScreener ? "second" : "first",
            Llm.ModelFor(secondScreener ? "screening-second" : "screening"), r.Inclusion, r.Exclusion, subject, paper.Title, paper.Abstract, paper.JournalSource, paper.PublishedDate, string.Join(";", paper.Authors ?? new()));
        if (Cache.TryGet<ScreeningAnswer>("screening", key, out var cached) && cached != null && ScreeningAnswer.Validate(cached) == null)
            return (cached.Normalized(), true);

        var answer = await ScreenPaperAsync(ctx.Chat, paper, r.Inclusion, r.Exclusion, secondScreener, subject);
        Cache.Set("screening", key, answer);
        return (answer, false);
    }

    private void ApplyOutcome(RunContext ctx, ScreeningOutcome o, string origin)
    {
        var state = ctx.State;
        var stats = state.Stats;
        var paper = o.Paper;
        var apa = ApaCitationBuilder.Build(paper);
        var flags = o.Flags.Count > 0 ? o.Flags.ToList() : null;
        bool suspected = PromptSafety.AnyStrong(flags);
        if (suspected) stats.InjectionSuspected++;
        stats.CacheHits += o.CacheHits;

        ScreeningLog Log(string decision, string reasoning, string summary) => new(
            paper.Id, paper.Title, decision, reasoning, apa.Citation, summary,
            apa.VenueType, apa.VenueName, apa.Year, paper.Authors, paper.Doi, paper.Url, paper.Abstract,
            InjectionFlags: flags, Origin: origin, CitedByCount: paper.CitedByCount, Details: apa.Details);

        if (o.Error != null)
        {
            stats.ScreeningErrors++;
            state.Phases.Screening.Add(Log("Error", $"Not screened: the model call failed ({o.Error}).", "N/A"));
            return;
        }

        if (o.FailedPeerReview)
        {
            stats.FailedPeerReviewCheck++;
            stats.Screened++;
            state.Phases.Screening.Add(Log("Excluded",
                "Excluded during post-retrieval pre-screening: Document was classified as an un-reviewed preprint or working paper, violating the active Peer-Reviewed Only configuration threshold.",
                "N/A") with { ExclusionReason = ExclusionReasons.NotPeerReviewed });
            return;
        }
        if (state.PeerReviewOnlyToggle) stats.PassedPeerReviewCheck++;

        var first = o.First!;
        var second = o.Second;
        bool agree = second == null || second.IsIncluded == first.IsIncluded;
        var third = agree ? null : o.Third;
        string decision = agree ? first.Decision : third?.Decision ?? "Included";
        string reasoning = agree ? first.Reasoning : DisagreementReasoning(first, second!, third);
        string? confidence = LowestConfidence(first.Confidence, second?.Confidence, third?.Confidence);
        bool noAbstract = string.IsNullOrWhiteSpace(paper.Abstract);
        if (noAbstract)
        {
            confidence = "low";
            reasoning = "(No abstract was available, so this decision rests on the title and venue only.) " + reasoning;
        }
        bool uncertain = !agree || confidence == "low" || suspected;

        stats.Screened++;
        if (decision == "Included") stats.Included++; else stats.Excluded++;
        if (second != null)
        {
            stats.DualScreened++;
            ctx.DualPairs.Add((first.IsIncluded, second.IsIncluded));
            if (!agree) stats.ScreeningDisagreements++;
            if (third != null) stats.DisagreementsSettled++;
            if (third is { IsIncluded: false }) stats.DisagreementsExcluded++;
        }
        if (uncertain) stats.UncertainDecisions++;

        state.Phases.Screening.Add(Log(decision, reasoning, first.BriefSummary) with
        {
            SecondDecision = second?.Decision,
            SecondReasoning = second?.Reasoning,
            Confidence = confidence,
            Uncertain = uncertain,
            FromCache = o.CacheHits > 0 && o.CacheHits == (second == null ? 1 : 2) + (o.ThirdTried ? 1 : 0),
            ExclusionReason = decision == "Excluded" ? third?.ExclusionReason ?? first.ExclusionReason ?? second?.ExclusionReason ?? ExclusionReasons.Unspecified : null,
            CriteriaParts = first.CriteriaParts,
            SecondCriteriaParts = second?.CriteriaParts,
            RecordSubject = first.RecordSubject,
            OnSubject = first.OnSubject,
            SecondRecordSubject = second?.RecordSubject,
            SecondOnSubject = second?.OnSubject,
            ThirdDecision = third?.Decision,
            ThirdReasoning = third?.Reasoning,
            ThirdCriterion = third?.Criterion,
        });
    }

    private static string DisagreementReasoning(ScreeningAnswer first, ScreeningAnswer second, ThirdReadingAnswer? third)
    {
        string disagreed = $"The two independent screenings disagreed (first: {first.Decision}, second: {second.Decision})";
        return third == null
            ? $"{disagreed}, and the third reading could not be completed, so the record was kept and flagged for human attention. First screening: {first.Reasoning}"
            : $"{disagreed}. A third reading against the criteria settled it as {third.Decision}, on \"{third.Criterion}\": {third.Reasoning} The record is flagged for human attention. First screening: {first.Reasoning}";
    }

    private static string? LowestConfidence(params string?[] values)
    {
        var known = values.Where(v => v != null).ToList();
        if (known.Count == 0) return null;
        return known.Contains("low") ? "low" : known.Contains("medium") ? "medium" : "high";
    }

    private static void FinishDualScreeningStats(RunContext ctx)
    {
        if (ctx.DualPairs.Count == 0) return;
        ctx.State.Stats.ScreeningKappa = Math.Round(ScreeningConfusion.From(ctx.DualPairs).CohensKappa, 3);
    }
}
