using Microsoft.AspNetCore.Components;

namespace AuBtechReviewAgent.Components.Pages;

// Following a run: reading its state file, subscribing to progress, the blind sample (#1029), the reframe pause (#1384,
// Home.Reframe.cs) and the human screening check; the blind sample's panel gets the model's decisions only once the ledger holds the person's (Scored). The engine is shared
// by all users, so the page reacts only to its own run. The ledger is parsed only when it changed since the last tick
// (issue #306), and if the page went away while the state was shown, the loop ends or tries again next tick. The saved
// ledger can be a little behind the live events, so the progress bar never moves back. While the review is written and
// checked the ledger is not saved, so a page opened then would show the last saved step (extraction) until the next
// event, which can be minutes away; the page takes the run's live step instead.
//
// A finished run counts its citations from the audit, as its report does, so both pages give the same numbers; while
// the run is going there is no tally. While the run is queued, the page shows its place in line and a rough wait, from
// the one line every review shares.
public partial class Home
{
    internal bool awaitingReview;
    internal IReadOnlyList<AuBtechReviewAgent.ScreeningLog>? reviewLogs;
    internal AuBtechReviewAgent.BlindSampleRecord? blindSample;
    internal IReadOnlyList<AuBtechReviewAgent.BlindSampleItem>? blindItems;
    internal bool blindSending;
    internal string? blindError;
    internal CancellationTokenSource? monitorCts;
    internal bool subscribed;

    internal void AttachToRun(Guid id)
    {
        if (id != currentSessionId) editingNew = false;
        currentSessionId = id;
        var state = ReviewEngine.LoadState(id);
        if (state == null)
        {
            stage = "";
            failureMessage = "This run could not be found. It may have expired and been deleted.";
            isSearching = false;
            return;
        }

        ApplyState(state, File.Exists(StatePath(id)) ? SafeRead(StatePath(id)) : null);
        isSearching = ReviewEngine.IsRunActive(id);
        if (isSearching)
        {
            Subscribe();
            StartLogMonitoringLoop();
        }
    }

    internal AuBtechReviewAgent.VerdictTally? citationTally;

    internal string StatePath(Guid id) =>
        Path.Join(Runs.FolderOf(id), "transparent-process.json");

    internal static string? SafeRead(string path)
    {
        try
        {
            using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fileStream);
            return reader.ReadToEnd();
        }
        catch { return null; }
    }

    internal void ApplyState(AuBtechReviewAgent.ReviewState state, string? rawJson)
    {
        var s = AuBtechReviewAgent.RunProgress.KeepFurthest(State.Stats, state.Stats);
        if (ReviewEngine.LiveStats(currentSessionId) is { } live)
            lock (live) s = AuBtechReviewAgent.RunProgress.KeepFurthest(live, s);
        State.Stats = s;
        State.RemovedBeforeScreening = state.RemovedBeforeScreening;
        State.SearchStringYields = state.SearchStringYields;
        State.ExclusionGroups = AuBtechReviewAgent.ExclusionReasons.Count(state.Phases.Screening);
        runInfo = state;
        totalIdentified = s.TotalIdentified;
        screenedCount = s.Screened;
        excludedCount = s.Excluded + s.FailedPeerReviewCheck;
        includedCount = s.Included;
        State.PassedPeerReviewCount = s.PassedPeerReviewCheck;
        State.FailedPeerReviewCount = s.FailedPeerReviewCheck;
        stage = s.ProcessingStage;
        citationTally = stage == AuBtechReviewAgent.RunStages.StageComplete
            ? AuBtechReviewAgent.VerdictTally.ForRun(Runs.FolderOf(currentSessionId), s) : null;
        queuePosition = s.QueuePosition;
        failureMessage = state.FailureMessage;
        completedUtc = state.CompletedUtc;
        awaitingReview = stage == AuBtechReviewAgent.RunStages.StageAwaitingReview && ReviewEngine.IsAwaitingScreeningReview(currentSessionId);
        blindSample = awaitingReview && state.BlindSampleRequested && state.BlindSample is { Resolved: false, Outcome: null } b ? b : null;
        blindItems = blindSample == null ? null : AuBtechReviewAgent.BlindScreeningSample.Items(blindSample, state.Phases.Screening);
        if (awaitingReview && blindSample == null) reviewLogs ??= state.Phases.Screening.ToList();
        else reviewLogs = null;
        ApplyReframe(state);
        if (rawJson != null) rawJsonLogs = rawJson;
    }

    internal void Subscribe()
    {
        if (subscribed) return;
        ReviewEngine.OnProgressUpdated += HandleEngineProgress;
        subscribed = true;
    }

    internal void Unsubscribe()
    {
        if (!subscribed) return;
        ReviewEngine.OnProgressUpdated -= HandleEngineProgress;
        subscribed = false;
    }

    internal void OnScreeningReviewSubmitted()
    {
        awaitingReview = false;
        reviewLogs = null;
        stage = AuBtechReviewAgent.RunStages.StageSynthesizing;
        StateHasChanged();
    }

    internal void OnBlindSampleSent(IReadOnlyList<AuBtechReviewAgent.ScreeningOverride> decisions)
    {
        blindSending = true;
        blindError = null;
        if (ReviewEngine.SubmitScreeningReview(currentSessionId, decisions, editKey))
        {
            awaitingReview = false;
            blindSample = null;
            blindItems = null;
        }
        else blindError = "This run is no longer waiting for you (it may have timed out or the server restarted).";
        blindSending = false;
        StateHasChanged();
    }

    internal void StartLogMonitoringLoop()
    {
        monitorCts?.Cancel();
        monitorCts = new CancellationTokenSource();
        var token = monitorCts.Token;
        Guid runId = currentSessionId;
        var ledger = new AuBtechReviewAgent.RunLedgerWatch(StatePath(runId));

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested && isSearching && runId == currentSessionId)
            {
                try { await Task.Delay(1000, token); } catch (TaskCanceledException) { break; }
                if (ledger.Read() is not { } read) continue;
                var (state, raw) = read;
                try
                {
                    await InvokeAsync(() =>
                    {
                        if (runId != currentSessionId) return;
                        ApplyState(state, raw);
                        StateHasChanged();
                    });
                }
                catch { Logger.LogDebug("The page went away while the run's state was shown."); }
            }
        });
    }

    internal void HandleEngineProgress(Guid runSessionId, ReviewStats updatedStats)
    {
        if (runSessionId != currentSessionId) return;

        InvokeAsync(() =>
        {
            State.Stats = updatedStats;
            totalIdentified = updatedStats.TotalIdentified;
            screenedCount = updatedStats.Screened;
            excludedCount = updatedStats.Excluded;
            includedCount = updatedStats.Included;
            
            State.PassedPeerReviewCount = updatedStats.PassedPeerReviewCheck;
            State.FailedPeerReviewCount = updatedStats.FailedPeerReviewCheck;
            
            stage = updatedStats.ProcessingStage;
            queuePosition = updatedStats.QueuePosition;
            excludedCount = updatedStats.Excluded + updatedStats.FailedPeerReviewCheck;
            if ((stage == AuBtechReviewAgent.RunStages.StageAwaitingReview && !awaitingReview) || (stage == AuBtechReviewAgent.RunStages.StageAwaitingReframe && !awaitingReframe))
            {
                var state = ReviewEngine.LoadState(currentSessionId);
                if (state != null) ApplyState(state, null);
            }
            if (AuBtechReviewAgent.RunStages.IsFinishedStage(stage))
            {
                if (isSearching) OnRunFinished();
                isSearching = false;
                if (stage == AuBtechReviewAgent.RunStages.StageComplete)
                    citationTally = AuBtechReviewAgent.VerdictTally.ForRun(Runs.FolderOf(currentSessionId), updatedStats);
            }
            
            StateHasChanged();
        });
    }

    internal string? QueueText() => stage == AuBtechReviewAgent.RunStages.StageQueued
        ? ReviewEngine.Coordinator.PlaceOf(currentSessionId)?.Text : null;
}
