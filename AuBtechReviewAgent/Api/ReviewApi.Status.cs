using System;

namespace AuBtechReviewAgent;

// Where a review stands: read from the live counters while it runs here, otherwise from its ledger. Between the start
// and the first save of the ledger the run has only its folder, so it is queued. The step is named as the run view
// names it: "Queued", one of the seven, or "Done". The verdicts and the downloads come once the run is Complete.
// Reframe is the pause for too few studies (#1384), read from the ledger once the run has paused.
public sealed partial class ReviewApi
{
    public ApiResult<ReviewStatus> Status(Guid runId, string baseUrl)
    {
        var header = _engine.LoadHeader(runId);
        if (header == null) return ApiProblems.NoRun();
        if (header.Module != ReviewMethod.SystematicKey) return ApiProblems.NotSystematic();

        var state = _engine.LoadState(runId);
        var stats = _engine.LiveStats(runId) ?? state?.Stats ?? new ReviewStats { ProcessingStage = RunStages.StageQueued };
        ReviewStatus status;
        lock (stats)
        {
            string stage = string.IsNullOrEmpty(stats.ProcessingStage) || stats.ProcessingStage == "Idle"
                ? RunStages.StageQueued : stats.ProcessingStage;
            int current = ReviewSteps.Current(stats, stage);
            bool done = stage == RunStages.StageComplete;
            status = new ReviewStatus(
                runId,
                stage,
                current < 0 ? 0 : ReviewSteps.Number(current),
                ReviewSteps.Count,
                StepName(current, stage),
                RunProgress.Percent(stats),
                stats.ProgressDetail ?? "",
                stats.QueuePosition,
                ReviewCounts.From(stats),
                done ? new ReviewVerdicts(stats.CitationsChecked, stats.CitationsSupported, stats.CitationsPartiallySupported,
                    stats.CitationsNotSupported, stats.CitationsUnverifiable, stats.CitationsInsufficientEvidence) : null,
                RunStages.IsFinishedStage(stage) ? state?.FailureMessage : null,
                stats.RunStartedUtc ?? header.StartedUtc,
                state?.CompletedUtc,
                LinksFor(runId, baseUrl),
                done ? DownloadsFor(runId, baseUrl) : null,
                state?.Reframe is { } reframe ? ApiReframe.From(reframe, stage == RunStages.StageAwaitingReframe && _engine.IsAwaitingReframe(runId)) : null);
        }
        return ApiResult<ReviewStatus>.Ok(status);
    }

    private static string StepName(int current, string stage)
    {
        if (current < 0) return "Queued";
        if (current >= ReviewSteps.Count) return stage == RunStages.StageComplete ? "Done" : ReviewSteps.All[ReviewSteps.Count - 1].Title;
        return ReviewSteps.All[current].Title;
    }

    internal static ReviewDownloads DownloadsFor(Guid runId, string baseUrl) => new(
        $"{baseUrl}/api/workspace/{runId}/archive",
        $"{baseUrl}/api/workspace/{runId}/references.bib",
        $"{baseUrl}/api/workspace/{runId}/references.ris",
        $"{baseUrl}/api/workspace/{runId}/screened.ris",
        $"{baseUrl}/api/workspace/{runId}/protocol.md");
}
