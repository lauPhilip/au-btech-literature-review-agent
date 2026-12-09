using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Modules.Multivocal.Pages;

// The state and actions of the lean grey literature review's planning page (WebReviewPage.razor). Proposing strings
// and planning are limited per browser address by the same ActionLimiter lines as the other forms, read during the
// prerender; the hidden Honeypot field stops a bot that fills it. Proposed strings fill the empty places first and never
// go past WebReviewPlan.MaxStrings, and they are remembered so the protocol can say which ones the person kept. The
// summary line says how many searches the run will use before it starts, because each one costs a Tavily credit. The
// edit key lives only in the browser that planned the run.
public partial class WebReviewPage
{
    [Parameter] public Guid? RunId { get; set; }

    [Inject] private AuBtechReviewAgent.ActionLimiter Actions { get; set; } = default!;

    [Inject] private Microsoft.AspNetCore.Http.IHttpContextAccessor HttpContextAccessor { get; set; } = default!;

    [PersistentState]
    public string? PrerenderClientAddress { get; set; }

    internal AuBtechReviewAgent.WebReviewPlan plan = new();
    private AuBtechReviewAgent.PlannedWebRun? planned;
    private string protocolText = "";
    private string? error, proposalError, honeypot;
    private bool proposing, saving, flagsConfirmed;

    private IReadOnlyList<string> Problems => Copy().Normalized().Problems();

    private List<string> FlagLines => plan.Flags().Select(f => f.ToString()).ToList();

    protected override void OnInitialized() =>
        PrerenderClientAddress ??= AuBtechReviewAgent.RunQuotaService.NormalizeClientAddress(HttpContextAccessor.HttpContext?.Connection.RemoteIpAddress);

    protected override void OnParametersSet()
    {
        planned = RunId is Guid id ? Planner.Load(id) : null;
        protocolText = RunId is Guid run ? Runs.ReadProtocol(run) ?? "" : "";
    }

    private AuBtechReviewAgent.WebReviewPlan Copy() =>
        System.Text.Json.JsonSerializer.Deserialize<AuBtechReviewAgent.WebReviewPlan>(System.Text.Json.JsonSerializer.Serialize(plan))!;

    internal string SummaryLine()
    {
        var problems = Problems;
        if (problems.Count > 0) return problems[0];
        int searches = Copy().Normalized().Credits;
        return $"The run will send {searches} search{(searches == 1 ? "" : "es")} and screen up to {searches * plan.Results} hits.";
    }

    private void FillExample()
    {
        plan = AuBtechReviewAgent.WebReviewPlan.Example();
        error = proposalError = null;
    }

    private async Task ProposeAsync()
    {
        if (proposing || string.IsNullOrWhiteSpace(plan.Question)) return;
        if (!Planner.CanPropose)
        {
            proposalError = "No model is set up on this server. Write your own strings.";
            return;
        }
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.ProposeStrings, PrerenderClientAddress ?? "unknown", out string limited))
        {
            proposalError = limited;
            return;
        }
        proposing = true;
        proposalError = null;
        try
        {
            var strings = await Planner.ProposeAsync(plan.Question);
            foreach (var text in strings)
                if (!plan.StringsProposed.Contains(text, StringComparer.OrdinalIgnoreCase)) plan.StringsProposed.Add(text);
            plan.SearchStrings.RemoveAll(string.IsNullOrWhiteSpace);
            foreach (var text in strings.Where(t => !plan.SearchStrings.Contains(t, StringComparer.OrdinalIgnoreCase)))
                if (plan.SearchStrings.Count < AuBtechReviewAgent.WebReviewPlan.MaxStrings) plan.SearchStrings.Add(text);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.LogInformation("Web search-string proposal failed: {Error}", ex.GetType().Name);
            proposalError = "The proposal did not work just now. Write your own strings, or try again.";
        }
        finally
        {
            proposing = false;
        }
    }

    private async Task PlanAsync()
    {
        if (saving) return;
        error = null;
        if (!string.IsNullOrEmpty(honeypot))
        {
            AuBtechReviewAgent.SiteRateLimits.LogRefusal("honeypot", PrerenderClientAddress ?? "unknown");
            error = "The tool is busy; try again later.";
            return;
        }
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.StartReview, PrerenderClientAddress ?? "unknown", out string tooMany))
        {
            error = tooMany;
            return;
        }
        saving = true;
        try
        {
            var lines = FlagLines;
            var (runId, editKey) = await Planner.CreateAsync(Copy(), flagsConfirmed ? lines : null);
            try { await JS.InvokeVoidAsync("traceableReview.saveEditKey", runId.ToString(), editKey); }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
            {
                Logger.LogDebug("Could not keep the edit key in this browser: {Message}", ex.Message);
            }
            Nav.NavigateTo($"/web-review/{runId}");
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
        }
        finally
        {
            saving = false;
        }
    }

    internal static string DateText(DateOnly? date) => date?.ToString("yyyy-MM-dd") ?? "";

    internal static DateOnly? DateOf(object? value) => DateOnly.TryParse(value?.ToString(), out var date) ? date : null;

    internal static string SitesText(IEnumerable<string> sites) => string.Join(", ", sites);

    internal static List<string> SitesOf(object? value) =>
        (value?.ToString() ?? "").Split(new[] { ',', ' ', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
}
