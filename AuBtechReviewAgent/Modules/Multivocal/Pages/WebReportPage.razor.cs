using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Modules.Multivocal.Pages;

// The web report page's state (WebReportPage.razor): the run's files, the open citation, and stepping through the
// citations to look at, as on the multivocal paper page. The page shows nothing until the run is "Reported" and every
// file the method is counted from is on file. Citations are stepped through in reading order: the summary first, then
// each theme. Moving focus and scrolling are conveniences, so a failure is only logged at debug level.
public partial class WebReportPage
{
    public const string SummaryId = "summary";
    public const string MethodId = "method";
    public const string FindingsId = "findings";
    public const string SourcesId = "sources";
    public const string ReferencesId = "references";

    [Parameter] public Guid RunId { get; set; }

    private AuBtechReviewAgent.WebReportFile? report;
    private AuBtechReviewAgent.WebReportText.Parts? parts;
    private IReadOnlyList<AuBtechReviewAgent.GreyReference> references = Array.Empty<AuBtechReviewAgent.GreyReference>();
    private IReadOnlyList<AuBtechReviewAgent.CitationSupportResult> checks = Array.Empty<AuBtechReviewAgent.CitationSupportResult>();
    private (string Field, int Sentence, int Reference)? openCitation;
    private int attentionIndex = -1;
    private int checkIndex = -1;
    private string checkFilter = AuBtechReviewAgent.ReportOutline.Flagged;
    private string? pendingFocus;
    private bool hasProtocol;

    public static string ThemeId(int index) => $"theme-{index + 1}";

    protected override void OnParametersSet()
    {
        if (!ModuleOptions.IsPreview("multivocal")) { Nav.NotFound(); return; }
        report = null;
        parts = null;
        if (Runs.LoadHeader(RunId)?.Stage != AuBtechReviewAgent.WebReportWriter.StageReported) return;
        var planned = Planner.Load(RunId);
        var search = Searcher.Load(RunId);
        var pages = Reader.Load(RunId);
        var findings = Finder.Load(RunId);
        var themes = Themer.Load(RunId);
        report = Writer.Load(RunId);
        if (planned == null || search == null || pages == null || findings == null || themes == null || report == null) { report = null; return; }
        parts = new AuBtechReviewAgent.WebReportText.Parts(planned.Plan, search, pages, findings, themes, report);
        checks = Writer.LoadAudit(RunId)?.SupportChecks ?? new List<AuBtechReviewAgent.CitationSupportResult>();
        references = AuBtechReviewAgent.WebReportWriter.References(report);
        hasProtocol = File.Exists(Path.Join(Runs.FolderOf(RunId), AuBtechReviewAgent.RunStore.ProtocolFile));
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (pendingFocus is not { } focusId) return;
        pendingFocus = null;
        await Call("traceableReview.focus", focusId);
    }

    private List<AuBtechReviewAgent.OutlineEntry> Outline
    {
        get
        {
            var outline = new List<AuBtechReviewAgent.OutlineEntry> { new(SummaryId, "1. Summary", 1), new(MethodId, "2. Method", 1), new(FindingsId, "3. What the web says", 1) };
            for (int k = 0; k < (report?.Sections.Count ?? 0); k++) outline.Add(new(ThemeId(k), $"3.{k + 1} {report!.Sections[k].Theme}", 2));
            outline.Add(new(SourcesId, "4. Sources", 1));
            outline.Add(new(ReferencesId, "References", 1));
            return outline;
        }
    }

    private int FieldRank(string field) =>
        field == AuBtechReviewAgent.WebReportFile.AnswerField ? 0 : 1 + (report?.Sections.FindIndex(s => s.Field == field) ?? 0);

    private List<AuBtechReviewAgent.CitationSupportResult> Attention => AuBtechReviewAgent.CitationView.Attention(checks, FieldRank);

    private void SetCheckFilter(string filter)
    {
        checkFilter = filter;
        checkIndex = -1;
    }

    private async Task StepCheck()
    {
        var list = AuBtechReviewAgent.ReportOutline.InOrder(checks, checkFilter, FieldRank);
        if (list.Count == 0) return;
        checkIndex = (checkIndex + 1) % list.Count;
        await OpenAsync(list[checkIndex]);
    }

    private async Task StepAttention(int delta)
    {
        var list = Attention;
        if (list.Count == 0) return;
        attentionIndex = ((attentionIndex < 0 && delta < 0 ? 0 : attentionIndex) + delta + list.Count) % list.Count;
        await OpenAsync(list[attentionIndex]);
    }

    private async Task OpenAsync(AuBtechReviewAgent.CitationSupportResult c)
    {
        openCitation = (c.Field, c.SentenceIndex, c.Reference);
        StateHasChanged();
        await Call("traceableReview.scrollTo", AuBtechReviewAgent.CitationView.CiteId(c.Field, c.SentenceIndex, c.Reference));
    }

    private Task Print() => Call("traceableReview.print");

    private async Task Call(string function, params object[] args)
    {
        try { await JS.InvokeAsync<bool>(function, args); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("The page script {Function} failed: {Message}", function, ex.Message);
        }
    }

    private void ToggleCitation(string field, int sentence, int reference)
    {
        bool closing = openCitation == (field, sentence, reference);
        openCitation = closing ? null : (field, sentence, reference);
        pendingFocus = closing ? null : $"verdict-{field}";
    }

    private void CloseCitation()
    {
        if (openCitation is { } open) pendingFocus = AuBtechReviewAgent.CitationView.CiteId(open.Field, open.Sentence, open.Reference);
        openCitation = null;
    }

    private static string ReferenceLine(AuBtechReviewAgent.GreyReference r) => AuBtechReviewAgent.GreyReferences.Line(r).Replace("*", "");
}
