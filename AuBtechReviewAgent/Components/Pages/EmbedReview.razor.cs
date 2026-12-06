using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;

namespace AuBtechReviewAgent.Components.Pages;

// The review widget other sites embed (issue #843): the short form, the start, and following the run. With no site
// listed the widget does not exist, also for a visitor who reached this page by navigating inside the site. The
// client's address is read while the page is prerendered (a plain request) and carried into the live connection. The
// fields are off in the prerendered page and come on once the live connection runs.
//
// The fields live in this component only. The key is never written to storage, to the address or to a log, and it is
// cleared as soon as the review has started. While the run goes, the saved ledger can be behind the live counters, so
// the page takes whichever is further along and the bar never moves back.
public partial class EmbedReview
{
    [Inject] private EmbedOptions Embed { get; set; } = default!;
    [Inject] private EmbedStarter Starter { get; set; } = default!;
    [Inject] private PrismaReviewEngine Engine { get; set; } = default!;
    [Inject] private IHttpContextAccessor HttpContextAccessor { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    [PersistentState] public string? PrerenderClientAddress { get; set; }

    private string Query { get; set; } = "";
    private string Inclusion { get; set; } = "";
    private string Objective { get; set; } = "";
    private string apiKey = "";
    private bool starting;
    private string errorTitle = "";
    private readonly List<string> errors = new();
    private IReadOnlyList<string>? flagged;

    private Guid runId;
    private string? editKey;
    private string stage = PrismaReviewEngine.StageQueued;
    private ReviewStats stats = new() { ProcessingStage = PrismaReviewEngine.StageQueued };
    private Timer? timer;

    protected override void OnInitialized()
    {
        if (!Embed.Enabled) { Nav.NotFound(); return; }
        PrerenderClientAddress ??= RunQuotaService.NormalizeClientAddress(HttpContextAccessor.HttpContext?.Connection.RemoteIpAddress);
    }

    private bool ready;

    protected override void OnAfterRender(bool firstRender)
    {
        if (!firstRender || ready) return;
        ready = true;
        StateHasChanged();
    }

    private void ChangeText() => flagged = null;

    private Task StartAnywayAsync() => BeginAsync(acceptFlagged: true);

    private Task StartAsync() => BeginAsync(acceptFlagged: false);

    private async Task BeginAsync(bool acceptFlagged)
    {
        if (starting) return;
        errors.Clear();
        flagged = null;
        starting = true;
        try
        {
            var start = await Starter.StartAsync(Query, Inclusion, Objective, apiKey, acceptFlagged, PrerenderClientAddress ?? "unknown", Nav.BaseUri.TrimEnd('/'));
            if (start.Started is { } started)
            {
                apiKey = "";
                runId = started.Id;
                editKey = started.EditKey;
                Follow();
            }
            else if (start.Flags != null) flagged = start.Flags;
            else
            {
                errorTitle = start.Title;
                errors.AddRange(start.Reasons ?? Array.Empty<string>());
            }
        }
        finally
        {
            starting = false;
        }
    }

    private void Follow()
    {
        Refresh();
        timer = new Timer(_ => _ = InvokeAsync(Refresh), null, 1500, 1500);
    }

    private void Refresh()
    {
        var saved = Engine.LoadState(runId);
        var latest = saved?.Stats ?? new ReviewStats { ProcessingStage = PrismaReviewEngine.StageQueued };
        if (Engine.LiveStats(runId) is { } live) lock (live) latest = RunProgress.KeepFurthest(live, latest);
        stats = RunProgress.KeepFurthest(stats, latest);
        stage = stats.ProcessingStage;
        if (PrismaReviewEngine.IsFinishedStage(stage)) { timer?.Dispose(); timer = null; }
        StateHasChanged();
    }

    public void Dispose() => timer?.Dispose();
}
