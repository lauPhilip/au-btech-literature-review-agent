using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Components.Pages;

// Starting a review, what happens when it finishes, and the tab title and announcements while it runs. The tab title
// shows the progress while running and "✓ Review ready" when the run finished here. The live region gets one short
// sentence that changes only when the step or the outcome changes: the kind of work the live line names, without its
// numbers, held for a few seconds when it flips (LiveAnnouncer). A run's title is its objective, or its query when it
// has none. The arXiv categories are sent only when arXiv is ticked and the field is not empty (empty means all of
// arXiv).
//
// Starting keeps this order. The text fields are checked before anything is reserved or spent: too-long fields are
// errors, and instruction-like phrases must be confirmed once (they are then recorded in the protocol). A bot that
// filled the hidden field is refused without a reason it could learn from. A typed key that its provider refuses never
// starts a run (issue #983), as on the API (#856); the developer tier may use a provider not yet offered (#1387). The
// run joins the one line for every review first, so a full line refuses it before anything is counted, and until the
// run is handed to the engine, any way out gives its place in line back. The run is counted before it starts, here on
// the server, so the check cannot be skipped from the browser and a double click cannot start two runs on one remaining
// slot. Only this browser gets the run's edit key (kept in its local storage, never shown), so the run link can be
// shared to read the report without letting anyone else delete or change the run. The engine gets the fields as typed:
// it runs the same check again, so it cleans them the same way and records the flags the reviewer confirmed, including
// text hidden in tag characters, which cleaning takes out.
//
// When a run fails or is cancelled, the quota slot is given back (a cancelled one once a day, a failed one only when it
// made no model call; the count is in the ledger the engine saved before it threw). The reason is stored in the run's
// ledger, and the engine has logged it with the run ID. The run goes in the address bar so a reload, a bookmark or
// another device can find it again, and on a phone, where the run panel is below the form, it is brought into view so
// the click visibly did something.
public partial class Home
{
    [Inject] private AuBtechReviewAgent.IModelKeyCheck KeyCheck { get; set; } = default!;

    internal string TabTitle()
    {
        if (!Composing && isSearching) return $"{AuBtechReviewAgent.RunProgress.Percent(State.Stats)}% · Your review";
        if (!Composing && finishedWhileOpen && stage == AuBtechReviewAgent.RunStages.StageComplete) return "✓ Review ready";
        if (!Composing && finishedWhileOpen && AuBtechReviewAgent.RunStages.IsFinishedStage(stage)) return "Run stopped · Your review";
        return RunId != null && !Composing ? "Your review" : "Start a review";
    }

    internal void OnRunFinished()
    {
        finishedWhileOpen = true;
        bool ok = stage == AuBtechReviewAgent.RunStages.StageComplete;
        _ = NotifyAsync(ok ? "Your review is ready" : "Your review stopped",
            ok ? "The report and its checked citations are ready in TraceableAI." : "Open TraceableAI to see what happened.");
    }

    internal async Task NotifyAsync(string title, string body)
    {
        try { await JS.InvokeAsync<bool>("traceableReview.notifyDone", title, body); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not show the browser notification: {Message}", ex.Message);
        }
    }

    internal async Task AskForNotification()
    {
        try { notifyPermission = await JS.InvokeAsync<string>("traceableReview.requestNotify"); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not ask for notification permission: {Message}", ex.Message);
        }
    }

    internal string Announcement()
    {
        if (Composing || !hasRun) return "";
        if (stage == AuBtechReviewAgent.RunStages.StageComplete) return "The review is complete. The report is ready.";
        if (stage == AuBtechReviewAgent.RunStages.StageFailed) return "The run failed. " + (failureMessage ?? "");
        if (stage == AuBtechReviewAgent.RunStages.StageInterrupted) return "The run was interrupted.";
        if (stage == AuBtechReviewAgent.RunStages.StageCancelled) return failureMessage ?? "The run was cancelled.";
        if (awaitingReview) return "The run is waiting for you to check the screening decisions.";
        if (stage == AuBtechReviewAgent.RunStages.StageQueued) return "The run is waiting for a free slot.";
        var line = AuBtechReviewAgent.LiveActivity.ForSystematic(State.Stats, stage, queuePosition);
        return liveAnnouncer.Next(line?.Announce ?? "The run has started.", DateTime.UtcNow);
    }

    private readonly AuBtechReviewAgent.LiveAnnouncer liveAnnouncer = new();

    internal void ToggleLog() => showLog = !showLog;

    internal string ObjectiveShown() =>
        !string.IsNullOrWhiteSpace(runInfo?.ReviewObjective) ? runInfo!.ReviewObjective
        : runInfo == null && !string.IsNullOrWhiteSpace(reviewObjective) ? reviewObjective
        : runInfo?.SearchQuery ?? searchQuery;

    internal List<string>? ArxivCategoriesSent()
    {
        if (!State.SelectedSources.Contains("arxiv")) return null;
        var codes = AuBtechReviewAgent.ArxivCategories.Split(State.ArxivCategoriesText);
        return codes.Count == 0 ? null : codes;
    }

    internal string ArxivCategoriesShown() => string.Join(", ", runInfo != null
        ? runInfo.ArxivCategories ?? new List<string>()
        : AuBtechReviewAgent.ArxivCategories.Normalize(ArxivCategoriesSent()));

    internal List<string> SourcesShown() => runInfo?.SelectedSources ?? State.SelectedSources.ToList();

    internal async Task StartReviewProcess()
    {
        if (isSearching) return;

        var draft = new AuBtechReviewAgent.ReviewRequest(searchQuery, reviewObjective, inclusionCriteria, exclusionCriteria, maxResults,
            SynthesisDirective: synthesisTargetDirective, ArtifactKind: State.ArtifactKind, SearchStrings: reviewedSearchStrings,
            Method: ReviewMethod.Key, ResearchQuestions: AuBtechReviewAgent.ReviewInputGuard.ResearchQuestionLines(researchQuestionsText),
            SelectedSources: SelectedAvailableSources(), YearFrom: yearFrom, YearTo: yearTo, CitationChaining: State.CitationChaining,
            ArxivCategories: ArxivCategoriesSent(), ExtractionFields: AuBtechReviewAgent.StudyExtractor.FieldLines(State.ExtractionFields), Frame: State.QuestionFrame());
        if (IsRapid) draft = draft with { YearReason = yearReason, Audience = audience };
        if (IsLiving) draft = draft with { Living = livingPlan, UpdatesEarlierVersion = updateOf != null };
        inputCheck = AuBtechReviewAgent.ReviewInputGuard.Check(draft, ModuleOptions);
        if (!inputCheck.IsValid)
        {
            FocusFirstInvalidField();
            return;
        }
        string flagSignature = string.Join("|", inputCheck.Flags.Select(f => f.ToString()));
        if (inputCheck.Flags.Count > 0 && confirmedFlagSignature != flagSignature)
        {
            pendingFlagSignature = flagSignature;
            return;
        }

        if (!string.IsNullOrEmpty(State.Honeypot))
        {
            AuBtechReviewAgent.SiteRateLimits.LogRefusal("honeypot", clientAddress);
            quotaNotice = "The tool is busy; try again later.";
            return;
        }
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.StartReview, clientAddress, out string tooMany))
        {
            quotaNotice = tooMany;
            return;
        }

        if (await AuBtechReviewAgent.FormKeyCheck.RefusalAsync(KeyCheck, ReviewEngine.ServerLlm, runKeys) is { } refusal)
        {
            quotaNotice = refusal;
            return;
        }

        var runId = Guid.NewGuid();
        var admission = ReviewEngine.Coordinator.TryAdmit(runId, clientAddress);
        if (!admission.Admitted)
        {
            quotaNotice = admission.Refusal ?? "The tool is busy; try again later.";
            return;
        }

        bool launched = false;
        try
        {
            var tier = currentTier;
            if (!Quota.TryReserve(clientAddress, tier, out var reservedStatus, out var lease))
            {
                quotaStatus = reservedStatus;
                quotaNotice = reservedStatus.Message;
                return;
            }
            quotaStatus = reservedStatus;
            quotaNotice = "";

            var runSources = SelectedAvailableSources();
            if (runSources.Count == 0)
            {
                if (lease != null) Quota.Refund(lease);
                RefreshQuotaAndSources();
                quotaNotice = "Select at least one source.";
                return;
            }
            if (await SeedUpdateAsync(runId) is { } updateProblem)
            {
                if (lease != null) Quota.Refund(lease);
                quotaNotice = updateProblem;
                return;
            }
            int runMaxResults = Quota.MaxResultsFor(tier, maxResults);
            maxResults = runMaxResults;
            showLog = false;
            prefillNotice = null;
            pendingFlagSignature = null;

            State.Stats = new ReviewStats();
            State.RemovedBeforeScreening = new();
            State.SearchStringYields = new();
            State.ExclusionGroups = new();
            totalIdentified = 0;
            screenedCount = 0;
            excludedCount = 0;
            includedCount = 0;
            State.PassedPeerReviewCount = 0;
            State.FailedPeerReviewCount = 0;
            failureMessage = null;
            completedUtc = null;
            awaitingReview = false;
            reviewLogs = null;
            blindSample = null;
            stage = AuBtechReviewAgent.RunStages.StageQueued;
            isSearching = true;
            rawJsonLogs = "{\n  \"status\": \"Starting run...\"\n}";

            currentSessionId = runId;
            editKey = Runs.ClaimRun(runId);
            editKeyFor = runId;
            canEdit = true;
            try { await JS.InvokeAsync<bool>("traceableReview.saveEditKey", runId.ToString(), editKey); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
            {
                Logger.LogDebug("Could not keep the edit key in this browser: {Message}", ex.Message);
            }
            await ClearDraftAsync();
            editingNew = false;
            runInfo = null;
            var request = new AuBtechReviewAgent.ReviewRequest(
                draft.Query, draft.Objective, draft.Inclusion, draft.Exclusion, runMaxResults,
                requirePeerReview, draft.SynthesisDirective, runKeys, runSources, yearFrom, yearTo, State.ReviewScreeningFirst,
                DualScreening: State.DualScreening, CitationChaining: State.CitationChaining, ArtifactKind: State.ArtifactKind,
                SearchStrings: draft.SearchStrings, Method: ReviewMethod.Key,
                ResearchQuestions: draft.ResearchQuestions, ArxivCategories: draft.ArxivCategories, ExtractionFields: draft.ExtractionFields, Frame: draft.Frame);
            request = request with { BlindScreeningSample = State.BlindScreeningSample };
            request = request with { YearReason = draft.YearReason, Audience = draft.Audience };
            request = request with { Living = draft.Living };
            request = request with { ReframeWhenTooFew = true, ReframesRun = reframesRun };
            request = ForUpdate(request);
            reframesRun = null;
            reframe = null;
            awaitingReframe = false;

            Subscribe();

            launched = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    await ReviewEngine.RunReviewAsync(runId, request);
                }
                catch (Exception ex)
                {
                    if (lease != null) Quota.GiveBackAfter(lease, ex, ReviewEngine.LoadState(runId)?.RunSettings?.LlmCalls ?? 0);
                    Logger.LogDebug("Run {RunId} ended with {Error}", runId, ex.GetType().Name);
                }
                finally
                {
                    if (runId == currentSessionId)
                    {
                        await InvokeAsync(() =>
                        {
                            if (isSearching) OnRunFinished();
                            isSearching = false;
                            var final = ReviewEngine.LoadState(runId);
                            if (final != null) ApplyState(final, SafeRead(StatePath(runId)));
                            RefreshQuotaAndSources();
                            StateHasChanged();
                        });
                    }
                }
            });
        }
        finally
        {
            if (!launched) ReviewEngine.Coordinator.Withdraw(runId);
        }

        Nav.NavigateTo($"/review/{runId}", replace: true);
        StartLogMonitoringLoop();

        try { await JS.InvokeVoidAsync("traceableReview.revealOnSmallScreens", "run-panel"); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not scroll to the run panel: {Message}", ex.Message);
        }
    }
}
