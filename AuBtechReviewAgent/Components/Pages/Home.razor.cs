using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Components.Pages;

// The New review page's state: the form fields kept in UiStateContainer, the run being followed and the dialog fields.
// The markup is in Home.razor, HomeRunView.razor and HomeKeyDialog.razor. The research questions are kept as typed, one
// per line (ReviewInputGuard.ResearchQuestionLines splits them). The search strings are null until the reviewer
// previews them, and the model then chooses during the run; each preview is one model call, so a page gets a few. The
// input check holds the result of ReviewInputGuard for the last "Start review" click and the flags the user confirmed.
//
// The run quota's key is the client's address, read once when the component starts. It is captured during prerendering
// (a normal HTTP request, so the address is reliable) and carried into the interactive circuit through persisted
// component state, which Blazor Server protects with Data Protection so the browser cannot change it; the
// HttpContextAccessor value is only a fallback.
//
// The model key is for the provider chosen in the key dialog (modalProvider, #1387), from the providers the server
// offers; Mistral is stored as no provider, as before. A local model keeps its address and name with the keys (#1403). runKeys are the keys a run and the database list use: the visitor's own, plus ServerSourceKeys only on the developer
// tier (a valid developer access token, or local development), so the server's Elsevier and IEEE keys never reach an
// ordinary visitor, who searches Scopus and IEEE Xplore with keys they entered themselves (decision 2026-12-09).
//
// /review/{RunId} shows that run and resumes following it if it is still going: opening it (after a reload, from a
// bookmark, or from another device) attaches this page to that run, while plain /review keeps whatever run this tab
// already shows. A run made by another kind of review opens on that module's own pages. /review?from={runId} starts a
// new review with the settings of an earlier run, and ?method= is the kind chosen on the start page (/start); unknown
// or not-yet-available kinds fall back to the systematic review. The form shows while composing (no run on this page,
// or "New review" pressed); otherwise a compact summary of what was asked, so the run itself gets the attention. The
// criteria panel is null until the reviewer folds or opens it (then open from 1024 px only), and a field to focus after
// the next render that lives in the panel needs the panel open first.
//
// The tab title follows the progress (the page's head is not re-rendered; see TabTitleSync) and says a run finished
// while this page was open until the next run. A notice says when the draft was brought back, with a way to start with
// an empty form. The engine is a singleton, so the page unsubscribes when it goes: an event handler left behind would
// keep it alive forever. Browser storage can be unavailable (private window, blocked storage); the page then works
// without saved keys, and the form draft and notifications are restored independently of the keys.
public partial class Home
{
    [Inject] internal UiStateContainer State { get; set; } = default!;

    internal string searchQuery { get => State.SearchQuery; set => State.SearchQuery = value; }
    internal string reviewObjective { get => State.ReviewObjective; set => State.ReviewObjective = value; }
    internal string researchQuestionsText { get => State.ResearchQuestions; set => State.ResearchQuestions = value; }
    internal string inclusionCriteria { get => State.InclusionCriteria; set => State.InclusionCriteria = value; }
    internal string exclusionCriteria { get => State.ExclusionCriteria; set => State.ExclusionCriteria = value; }
    internal bool requirePeerReview { get => State.RequirePeerReview; set => State.RequirePeerReview = value; }
    internal string synthesisTargetDirective { get => State.SynthesisTargetDirective; set => State.SynthesisTargetDirective = value; }

    internal string rawJsonLogs { get => State.RawJsonLogs; set => State.RawJsonLogs = value; }
    internal int totalIdentified { get => State.TotalIdentified; set => State.TotalIdentified = value; }
    internal int screenedCount { get => State.ScreenedCount; set => State.ScreenedCount = value; }
    internal int excludedCount { get => State.ExcludedCount; set => State.ExcludedCount = value; }
    internal int includedCount { get => State.IncludedCount; set => State.IncludedCount = value; }
    internal bool isSearching { get => State.IsSearching; set => State.IsSearching = value; }

    internal int maxResults { get; set; } = 5;

    internal bool showKeyModal = false;
    internal AuBtechReviewAgent.UserApiKeys? sessionKeys = null;

    internal List<string>? reviewedSearchStrings;
    internal string? previewQuery;
    internal string? previewError;
    internal bool previewingStrings;
    internal int previewsLeft = 5;

    internal string clientAddress = "unknown";

    [PersistentState]
    public string? PrerenderClientAddress { get; set; }
    internal string adminToken = "";
    internal string modalAdminToken = "";

    internal AuBtechReviewAgent.InputCheck? inputCheck;
    internal string? pendingFlagSignature;
    internal string? confirmedFlagSignature;

    internal string quotaNotice = "";
    internal AuBtechReviewAgent.QuotaStatus quotaStatus = new(AuBtechReviewAgent.QuotaTier.Free, true, 0, 0, "");
    internal IReadOnlyDictionary<string, bool> sourceAvailability = new Dictionary<string, bool>();

    internal bool hasOwnMistralKey => !string.IsNullOrWhiteSpace(sessionKeys?.MistralApiKey);
    internal AuBtechReviewAgent.QuotaTier currentTier => Quota.ResolveTier(hasOwnMistralKey, adminToken);
    internal int maxResultsCeiling => Math.Min(Quota.MaxResultsFor(currentTier, 50), IsRapid ? AuBtechReviewAgent.RapidProfile.MaxRecordsPerSource : int.MaxValue);
    internal AuBtechReviewAgent.UserApiKeys? runKeys => currentTier == AuBtechReviewAgent.QuotaTier.Developer
        ? (sessionKeys ?? new AuBtechReviewAgent.UserApiKeys()) with { ServerSourceKeys = true } : sessionKeys;

    internal string modalMistral = "";
    internal string modalProvider = AuBtechReviewAgent.ModelProvider.Mistral.Name;
    internal string modalLocalUrl = "";
    internal string modalLocalModel = "";
    internal IReadOnlyList<AuBtechReviewAgent.ModelProvider> offeredProviders => AuBtechReviewAgent.ModelChoice.Offered(ReviewEngine.ServerLlm);
    internal AuBtechReviewAgent.ModelProvider modalProviderProfile =>
        offeredProviders.FirstOrDefault(p => p.Name == modalProvider) ?? AuBtechReviewAgent.ModelProvider.Mistral;
    internal string modalElsevier = "";
    internal string modalIeee = "";
    internal string modalScholar = "";

    [Inject] internal AuBtechReviewAgent.RunsOptions RunsOptions { get; set; } = default!;
    [Inject] internal AuBtechReviewAgent.ReviewModulesOptions ModuleOptions { get; set; } = default!;

    [Parameter] public Guid? RunId { get; set; }

    [SupplyParameterFromQuery(Name = "from")] public Guid? From { get; set; }

    [SupplyParameterFromQuery(Name = "method")] public string? MethodKey { get; set; }
    internal AuBtechReviewAgent.ReviewMethod ReviewMethod => AuBtechReviewAgent.ReviewMethods.AvailableOrDefault(MethodKey, ModuleOptions);
    internal bool IsRapid => ReviewMethod.Key == AuBtechReviewAgent.RapidProfile.Key;
    internal bool IsLiving => ReviewMethod.Key == AuBtechReviewAgent.LivingProfile.Key;
    internal Guid? prefilledFrom;
    internal string? prefillNotice;

    internal bool editingNew;
    internal bool Composing => !hasRun || editingNew;
    internal bool? criteriaOpen;
    internal AuBtechReviewAgent.ReviewState? runInfo;

    internal string yearReason { get; set; } = "";
    internal string audience { get; set; } = "";
    internal AuBtechReviewAgent.LivingPlan livingPlan { get; set; } = new();

    internal const string LabelClass = "ui-label";
    internal const string InputClass = "ui-input";

    internal int yearFrom
    {
        get => State.DateFrom.Year;
        set => State.DateFrom = new DateTime(Math.Clamp(value, 1900, DateTime.UtcNow.Year), 1, 1);
    }
    internal int yearTo
    {
        get => State.DateTo.Year;
        set => State.DateTo = new DateTime(Math.Clamp(value, 1900, DateTime.UtcNow.Year), 12, 31);
    }

    internal string? pendingFocus;

    internal static readonly HashSet<string> CriteriaFields = new() { "f-inclusion", "f-exclusion", "f-sources", "f-arxiv-categories", "f-directive", "f-year-reason", "f-living-cadence", "f-living-end", "f-living-quiet" };

    internal bool finishedWhileOpen;
    internal string notifyPermission = "unsupported";

    internal string lastSavedDraft = "";
    internal bool draftRestored;

    internal bool showStartEmpty;

    internal bool showLog;

    internal Guid currentSessionId
    {
        get => State.CurrentSessionId;
        set => State.CurrentSessionId = value;
    }
    internal bool hasRun => State.CurrentSessionId != Guid.Empty;

    internal string stage = "";
    internal int queuePosition;
    internal string? failureMessage;
    internal DateTime? completedUtc;
    internal static string AppVersionShort => AuBtechReviewAgent.RecordingChatCompletionService.AppVersion.Split('+')[0];
    protected override void OnInitialized()
    {
        PrerenderClientAddress ??= AuBtechReviewAgent.RunQuotaService.NormalizeClientAddress(HttpContextAccessor.HttpContext?.Connection.RemoteIpAddress);
        clientAddress = PrerenderClientAddress;
        RefreshQuotaAndSources();
    }

    protected override void OnParametersSet()
    {
        if (CheckUpdateParameter()) return;
        if (From is Guid from && from != Guid.Empty && from != prefilledFrom && !isSearching)
        {
            prefilledFrom = from;
            PrefillFrom(from);
            return;
        }
        if (RunId is Guid id && id != Guid.Empty && (id != currentSessionId || !subscribed))
        {
            if (AuBtechReviewAgent.ReviewModules.ElsewhereFor(Runs.LoadHeader(id), AuBtechReviewAgent.ReviewMethod.SystematicKey) is string elsewhere)
            {
                Nav.NavigateTo(elsewhere, replace: true);
                return;
            }
            AttachToRun(id);
        }
        else if (hasRun && !subscribed)
        {
            AttachToRun(currentSessionId);
        }
    }

    public void Dispose()
    {
        Unsubscribe();
        monitorCts?.Cancel();
        monitorCts?.Dispose();
        DropUploadedParent();
    }

    private AuBtechReviewAgent.Components.Layout.TabTitleSync? tabTitle;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await (tabTitle ??= new AuBtechReviewAgent.Components.Layout.TabTitleSync(JS, Logger)).UpdateAsync(TabTitle());
        await SaveDraftAsync();
        await RefreshEditAccessAsync();
        if (pendingFocus is { } fieldId)
        {
            pendingFocus = null;
            try { await JS.InvokeVoidAsync("traceableReview.focus", fieldId); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
            {
                Logger.LogDebug("Could not move focus to {Field}: {Message}", fieldId, ex.Message);
            }
        }
        if (keyModalJustOpened)
        {
            keyModalJustOpened = false;
            try { await JS.InvokeVoidAsync("traceableReview.trapFocus", "key-dialog"); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
            {
                Logger.LogDebug("Could not move focus into the key dialog: {Message}", ex.Message);
            }
        }
        if (firstRender)
        {
            try
            {
                var tokenResult = await SessionStorage.GetAsync<string>("developer_access_token");
                if (tokenResult.Success && !string.IsNullOrWhiteSpace(tokenResult.Value))
                {
                    adminToken = modalAdminToken = tokenResult.Value;
                }

                var result = await SessionStorage.GetAsync<string>("encrypted_byok_payload");
                if (result.Success && !string.IsNullOrWhiteSpace(result.Value))
                {
                    sessionKeys = JsonSerializer.Deserialize<AuBtechReviewAgent.UserApiKeys>(result.Value);
                    
                    if (sessionKeys != null)
                    {
                        modalMistral = sessionKeys.MistralApiKey ?? "";
                        modalProvider = sessionKeys.Provider ?? AuBtechReviewAgent.ModelProvider.Mistral.Name;
                        modalLocalUrl = sessionKeys.LocalBaseUrl ?? "";
                        modalLocalModel = sessionKeys.LocalModel ?? "";
                        modalElsevier = sessionKeys.ElsevierApiKey ?? "";
                        modalIeee = sessionKeys.IeeeApiKey ?? "";
                        modalScholar = sessionKeys.ScholarApiKey ?? "";
                    }
                }
                RefreshQuotaAndSources();
                await InvokeAsync(StateHasChanged);
            }
            catch (Exception ex)
            {
                Logger.LogDebug("Could not restore saved keys from browser storage: {Message}", ex.Message.Replace("\r", " ").Replace("\n", " "));
            }

            await RestoreDraftAsync();
            try { notifyPermission = await JS.InvokeAsync<string>("traceableReview.notifyPermission"); }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
            {
                Logger.LogDebug("Could not read the notification permission: {Message}", ex.Message);
            }
            StateHasChanged();
        }
    }
}
