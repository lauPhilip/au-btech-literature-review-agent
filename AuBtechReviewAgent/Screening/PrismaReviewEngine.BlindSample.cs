using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The blind sample in the run (#1029; the rules are in BlindScreeningSample). After screening the run draws the sample,
// writes it to the ledger and pauses as the human check does, through the same gate: the first submission holds the
// person's blind decisions (an exclusion's reason group in Note), the second how each disagreement is settled. The
// ledger is saved before the gate opens and the progress is sent again after, so a page that looked too early looks again. With no
// disagreement there is no second pause. If nobody answers within Runs:ScreeningReviewTimeoutHours, the model's
// decisions are kept and the ledger says so. The pause comes before the human check when both are asked for.
public partial class PrismaReviewEngine
{
    private async Task AwaitBlindSampleAsync(RunContext ctx)
    {
        var state = ctx.State;
        var sample = BlindScreeningSample.Draw(ctx.RunId, state.Phases.Screening);
        state.BlindSample = sample;
        if (sample.PaperIds.Count == 0)
        {
            sample.Outcome = "No record was screened against the criteria, so no blind sample was drawn.";
            return;
        }

        int hours = Math.Max(1, _runsOptions.ScreeningReviewTimeoutHours);
        var decisions = await WaitAtGateAsync(ctx, "Waiting for your blind screening of a sample", hours);
        if (decisions == null)
        {
            sample.Outcome = $"No blind decisions were submitted within {hours} hours, so no agreement could be measured.";
            return;
        }

        BlindScreeningSample.Score(sample, state.Phases.Screening, decisions);
        if (sample.Disagreements.Count == 0)
        {
            sample.Resolved = true;
            await PublishAsync(ctx);
            return;
        }

        var resolutions = await WaitAtGateAsync(ctx, "Waiting for you to settle the disagreements", hours);
        BlindScreeningSample.Resolve(state, sample, resolutions);
        if (resolutions == null) sample.Outcome = $"The disagreements were not settled within {hours} hours, so the model's decisions were kept.";
        await PublishAsync(ctx);
    }

    private async Task<IReadOnlyList<ScreeningOverride>?> WaitAtGateAsync(RunContext ctx, string message, int hours)
    {
        ctx.State.Stats.ProcessingStage = RunStages.StageAwaitingReview;
        ReportProgress(ctx.RunId, ctx.State, RunProgress.Review, 0, message);
        await PublishAsync(ctx);
        Coordinator.OpenScreeningReview(ctx.RunId);
        ReportProgress(ctx.RunId, ctx.State, RunProgress.Review, 0, message);
        return await Coordinator.WaitForScreeningReviewAsync(ctx.RunId, TimeSpan.FromHours(hours), ctx.Stop);
    }
}
