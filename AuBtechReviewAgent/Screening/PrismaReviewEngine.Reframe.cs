using System;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The pause when screening left too few studies (TopicReframe, issue #1384). It runs only when the request asks for it
// (ReframeWhenTooFew: the web form does, an API caller may), after the human checks and before full texts are read or
// anything is written, so a topic that found too little costs no writing. The suggestions and their counts are saved
// to reframe.json and the ledger before the gate opens. "Continue" goes on with the studies found; a new phrase stops
// the run as cancelled, with the phrase in the reason, so the page can start a new run from it. If nobody answers
// within Runs:ScreeningReviewTimeoutHours the run goes on, and the outcome says so.
public partial class PrismaReviewEngine
{
    public bool IsAwaitingReframe(Guid runId) => Coordinator.IsAwaitingReframe(runId);

    public bool SubmitReframe(Guid runId, ReframeChoice choice, string? editKey = null) =>
        CanEdit(runId, editKey) && Coordinator.SubmitReframe(runId, choice);

    private async Task AwaitReframeAsync(RunContext ctx)
    {
        var state = ctx.State;
        const string message = "Waiting for you: the search found too few studies";
        state.Reframe = await TopicReframe.RunAsync(ctx.Chat, ctx.Sources, state, ctx.Workspace, ctx.Stop);
        state.Stats.ProcessingStage = RunStages.StageAwaitingReframe;
        ReportProgress(ctx.RunId, state, RunProgress.Review, 0, message);
        await PublishAsync(ctx);
        Coordinator.OpenReframe(ctx.RunId);
        ReportProgress(ctx.RunId, state, RunProgress.Review, 0, message);

        int hours = Math.Max(1, _runsOptions.ScreeningReviewTimeoutHours);
        var choice = await Coordinator.WaitForReframeAsync(ctx.RunId, TimeSpan.FromHours(hours), ctx.Stop);
        string? query = choice is { Continue: false } ? TopicReframe.CleanQuery(choice.Query) : null;
        if (choice is { Continue: false } && query == null) choice = choice with { Continue = true };
        state.Reframe.Choice = choice == null ? null : choice.Continue ? ReframeFile.Continued : ReframeFile.Reframed;
        state.Reframe.ChosenQuery = query;
        state.Reframe.Outcome = TopicReframe.OutcomeOf(state.Reframe, choice, hours);
        TopicReframe.Save(state.Reframe, ctx.Workspace);
        await PublishAsync(ctx);
        if (query == null) return;

        Coordinator.Cancel(ctx.RunId, RunCancelReason.Clean($"Stopped to search again for \"{query}\", because the search found too few studies."));
        ctx.Stop.ThrowIfCancellationRequested();
    }
}
