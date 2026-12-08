using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Modules.Multivocal.Pages;

// The paper page's state: the run's files, the open citation, and stepping through the citations to look at. A run made
// by another kind of review is sent to its own page. Only for display, a question answered in code is shown by its
// answer in code (issue #458). The line under the title says what the review rests on and what was checked, all counted
// in code, and the heading of the citation-check card gives the citations checked, the same number as that line and the
// check note, with the removed ones on their own (#467: the card said 1419 where the rest of the page said 1283). The
// citation-check panel (from 1500 px) steps through the citations that need attention in the paper's reading order.
// Moving focus and scrolling are conveniences: the citation is open and the bar shows which one it is, so the page
// works without them, and a failure is only logged at debug level. Tier 0 is an academic source, which has no outlet
// tier. The paper's self-check (self-check.json, #1097) is shown under the references when the run saved one.
public partial class MultivocalPaperPage
{
    [Parameter] public Guid RunId { get; set; }

    private MultivocalReportInput? input;
    private MultivocalPaperFile? paper;
    private MultivocalCitationAudit? audit;
    private IReadOnlyList<GreyReference> references = Array.Empty<GreyReference>();
    private IReadOnlyList<CitationSupportResult> checks = Array.Empty<CitationSupportResult>();
    private (string Field, int Sentence, int Reference)? openCitation;
    private int attentionIndex = -1;
    private string? pendingFocus;
    private ArticleInfo? articleInfo;
    private PaperSelfCheckFile? selfCheck;

    protected override void OnParametersSet()
    {
        var module = ReviewModules.Find("multivocal")!;
        if (!ModuleOptions.CanOpen(module)) { Nav.NotFound(); return; }
        if (ReviewModules.ElsewhereFor(Runs.LoadHeader(RunId), module.Key) is string elsewhere)
        {
            Nav.NavigateTo(elsewhere, replace: true);
            return;
        }
        input = Reporter.LoadInput(RunId);
        paper = Writer.Load(RunId);
        if (paper != null && input != null) paper.Results = MultivocalPaper.ShownResults(input, paper);
        audit = Writer.LoadAudit(RunId);
        checks = audit?.SupportChecks ?? new List<CitationSupportResult>();
        references = input == null ? Array.Empty<GreyReference>() : GreyReferences.Build(input.Ledger, input.Pages, input.Extraction);
        selfCheck = MultivocalSelfCheck.Load(Runs.FolderOf(RunId));
        articleInfo = input != null && paper?.CheckedUtc != null
            ? MultivocalArticleInfo.For(input, paper, File.Exists(Path.Join(Runs.FolderOf(RunId), "protocol.md")))
            : null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (pendingFocus is { } focusId)
        {
            pendingFocus = null;
            try { await JS.InvokeAsync<bool>("traceableReview.focus", focusId); }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException)
            {
                Logger.LogDebug("Could not move the focus: {Message}", ex.Message);
            }
        }
    }

    private int FieldRank(string field)
    {
        if (field == MultivocalWriter.RationaleField) return -1;
        int result = paper?.Results.FindIndex(r => r.Field == field) ?? -1;
        if (result >= 0) return 1 + result;
        int answer = paper?.Answers.FindIndex(a => a.Field == field) ?? -1;
        if (answer >= 0) return 1000 + answer;
        return field switch
        {
            MultivocalWriter.DiscussionField => 2000,
            MultivocalWriter.LimitationsField => 2001,
            MultivocalWriter.ImplicationsField => 2002,
            MultivocalWriter.FutureResearchField => 2003,
            MultivocalWriter.SummaryField => 3000,
            _ => 4000,
        };
    }

    private List<CitationSupportResult> Attention => CitationView.Attention(checks, FieldRank);

    private List<OutlineEntry> Outline => ReportOutline.Multivocal(paper!);

    private string RunLine
    {
        get
        {
            var flow = MultivocalPaperParts.Flow(input!);
            return $"{flow.Extracted} sources · {flow.Found} found · {flow.Themes} themes · {checks.Count} citations checked";
        }
    }

    public static string CheckedHeading(VerdictTally counts)
    {
        int checkedCount = counts.Total - counts.Removed;
        string text = $"{checkedCount} {(checkedCount == 1 ? "citation" : "citations")} checked against the sources";
        return counts.Removed == 0 ? text : $"{text}, and {counts.Removed} removed";
    }

    private string checkFilter = ReportOutline.Flagged;
    private int checkIndex = -1;

    private void SetCheckFilter(string filter)
    {
        checkFilter = filter;
        checkIndex = -1;
    }

    private async Task StepCheck()
    {
        var list = ReportOutline.InOrder(checks, checkFilter, FieldRank);
        if (list.Count == 0) return;
        checkIndex = (checkIndex + 1) % list.Count;
        var c = list[checkIndex];
        openCitation = (c.Field, c.SentenceIndex, c.Reference);
        StateHasChanged();
        try { await JS.InvokeAsync<bool>("traceableReview.scrollTo", CitationView.CiteId(c.Field, c.SentenceIndex, c.Reference)); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not scroll to the citation: {Message}", ex.Message);
        }
    }

    private async Task PrintPaper()
    {
        try { await JS.InvokeAsync<bool>("traceableReview.print"); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not open the print window: {Message}", ex.Message);
        }
    }

    private async Task StepAttention(int delta)
    {
        var list = Attention;
        if (list.Count == 0) return;
        attentionIndex = ((attentionIndex < 0 && delta < 0 ? 0 : attentionIndex) + delta + list.Count) % list.Count;
        var c = list[attentionIndex];
        openCitation = (c.Field, c.SentenceIndex, c.Reference);
        StateHasChanged();
        try { await JS.InvokeAsync<bool>("traceableReview.scrollTo", CitationView.CiteId(c.Field, c.SentenceIndex, c.Reference)); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not scroll to the citation: {Message}", ex.Message);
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
        if (openCitation is { } open) pendingFocus = CitationView.CiteId(open.Field, open.Sentence, open.Reference);
        openCitation = null;
    }

    private static string ReferenceLine(GreyReference r) => GreyReferences.Line(r).Replace("*", "");

    private static string Ordinal(int n) => n switch { 0 => "none (academic)", 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };
}
