using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Components.Pages;

// What the reader does on the report page: open and step through citations, notes, re-checks, copy, print and delete. A
// note open for editing is named "study-3" or "citation-field-2-3". The citations that need a reader's attention
// (partly or not supported) come in the order they appear in the report, and the citation-check panel (from 1500 px)
// steps through them. After the next render the focus goes to the verdict box when a citation opens, and back to its
// number when it closes. A source opens at its open-access copy, else its DOI, else its page, and only at an http(s)
// address.
//
// Re-checking one citation after the run goes through PrismaReviewEngine.RecheckCitationAsync: five a run, and on top a
// limit per address, read during the prerender as the review form reads it, so many runs cannot be re-checked in a
// loop. The statement on AI use for this run (section 6.4) can be copied, with a confirmation; if the browser refuses
// the clipboard the text stays on the page to select by hand. Printing is a convenience (Ctrl+P works too), and a
// closed tab ends either quietly. The run's edit key comes from this browser's storage: only the browser that started
// the run can change it.
public partial class SpecMatrix
{
    internal bool confirmDelete;
    internal bool deleted;

    internal void DeleteRun()
    {
        confirmDelete = false;
        if (Runs.DeleteRun(State.CurrentSessionId, editKey))
        {
            deleted = true;
            State.CurrentSessionId = Guid.Empty;
            report = new PrismaReport();
        }
    }

    internal Dictionary<string, string> fullTextUrls = new();
    internal List<AuBtechReviewAgent.ReviewerNote> notes = new();
    internal string? editingNote;
    internal string noteDraft { get; set; } = "";
    internal string? noteMessage;

    internal static string? DoiUrl(string? doi) =>
        string.IsNullOrWhiteSpace(doi) ? null : "https://doi.org/" + Uri.EscapeDataString(doi.Trim()).Replace("%2F", "/");

    internal async Task SaveNoteAsync(string kind, int reference, string field, int sentence)
    {
        bool saved = await Runs.SaveNoteAsync(State.CurrentSessionId, editKey, kind, reference, noteDraft, field, sentence);
        if (saved)
        {
            notes = Runs.LoadNotes(State.CurrentSessionId).ToList();
            editingNote = null;
            noteMessage = null;
        }
        else
        {
            noteMessage = "The note could not be saved. Only the browser that started this run can add notes.";
        }
    }

    internal List<AuBtechReviewAgent.CitationRecheck> rechecks = new();
    internal int rechecksLeft;
    internal bool rechecking;
    internal string? recheckMessage;
    internal bool recheckFailed;

    internal AuBtechReviewAgent.CitationRecheck? RecheckOf((string Field, int Sentence, int Reference) c) =>
        rechecks.LastOrDefault(r => r.Field == c.Field && r.SentenceIndex == c.Sentence && r.Reference == c.Reference);

    [Inject] private Microsoft.AspNetCore.Http.IHttpContextAccessor HttpContextAccessor { get; set; } = default!;
    [Inject] private AuBtechReviewAgent.ActionLimiter Actions { get; set; } = default!;

    [PersistentState]
    public string? PrerenderClientAddress { get; set; }

    protected override void OnInitialized() =>
        PrerenderClientAddress ??= AuBtechReviewAgent.RunQuotaService.NormalizeClientAddress(HttpContextAccessor.HttpContext?.Connection.RemoteIpAddress);

    internal async Task RecheckAsync((string Field, int Sentence, int Reference) c)
    {
        if (rechecking) return;
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.Recheck, PrerenderClientAddress ?? "unknown", out string limited))
        {
            recheckMessage = limited;
            recheckFailed = true;
            return;
        }
        rechecking = true;
        recheckMessage = null;
        recheckFailed = false;
        try
        {
            var result = await ReviewEngine.RecheckCitationAsync(State.CurrentSessionId, c.Field, c.Sentence, c.Reference, editKey: editKey);
            await LoadAuditAsync(Runs.FolderOf(State.CurrentSessionId));
            recheckMessage = $"Checked again: {VerdictLabel(result.Verdict).ToLowerInvariant()}, against the {result.EvidenceBasis}.";
        }
        catch (AuBtechReviewAgent.PrismaReviewEngine.RecheckException ex)
        {
            recheckMessage = ex.Message;
            recheckFailed = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            recheckMessage = "The check could not be run just now (the model or the paper's server did not answer). Try again later.";
            recheckFailed = true;
        }
        finally
        {
            rechecking = false;
        }
    }

    internal AuBtechReviewAgent.CitationSupportResult? FindCheck(string field, int sentence, int reference) =>
        auditChecks.FirstOrDefault(c => c.Field == field && c.SentenceIndex == sentence && c.Reference == reference);

    internal static string CiteId(string field, int sentence, int reference) => AuBtechReviewAgent.CitationView.CiteId(field, sentence, reference);

    private int ReadingRank(string field) => AuBtechReviewAgent.CitationView.FieldRank(field,
        report.SynthesisSections.Select(x => x.Field).ToList(), AuBtechReviewAgent.ReportOutline.ResultsAnswers(report).Count > 0);

    internal List<AuBtechReviewAgent.CitationSupportResult> AttentionList =>
        AuBtechReviewAgent.CitationView.Attention(auditChecks, ReadingRank);
    internal int attentionIndex = -1;

    internal async Task StepAttention(int delta)
    {
        var list = AttentionList;
        if (list.Count == 0) return;
        attentionIndex = ((attentionIndex < 0 && delta < 0 ? 0 : attentionIndex) + delta + list.Count) % list.Count;
        await OpenAndScrollAsync(list[attentionIndex]);
    }

    internal string checkFilter = AuBtechReviewAgent.ReportOutline.Flagged;
    internal int checkIndex = -1;

    internal void SetCheckFilter(string filter)
    {
        checkFilter = filter;
        checkIndex = -1;
    }

    internal async Task StepCheck()
    {
        var list = AuBtechReviewAgent.ReportOutline.InOrder(auditChecks, checkFilter,
            ReadingRank);
        if (list.Count == 0) return;
        checkIndex = (checkIndex + 1) % list.Count;
        await OpenAndScrollAsync(list[checkIndex]);
    }

    internal async Task OpenAndScrollAsync(AuBtechReviewAgent.CitationSupportResult c)
    {
        openCitation = (c.Field, c.SentenceIndex, c.Reference);
        StateHasChanged();
        try { await JS.InvokeAsync<bool>("traceableReview.scrollTo", CiteId(c.Field, c.SentenceIndex, c.Reference)); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug("Could not scroll to the citation: {Message}", ex.Message);
        }
    }

    internal string? SourceLink(int reference)
    {
        var row = tableRecords.FirstOrDefault(t => t.ReferenceNumber == reference);
        if (row == null) return null;
        if (fullTextUrls.TryGetValue(row.PaperId, out var pdf) && AuBtechReviewAgent.WebAddress.IsHttp(pdf)) return pdf;
        return DoiUrl(row.Doi) ?? (AuBtechReviewAgent.WebAddress.IsHttp(row.Url) ? row.Url : null);
    }

    internal string? pendingFocus;

    internal void ToggleCitation(string field, int sentence, int reference)
    {
        bool closing = openCitation == (field, sentence, reference);
        openCitation = closing ? null : (field, sentence, reference);
        pendingFocus = closing ? null : $"verdict-{field}";
    }

    internal string aiStatement = "";
    internal string aiShort = "";
    internal List<string> researchQuestions = new();
    internal string? copyNotice;

    internal async Task CopyStatement(string text, string what)
    {
        bool copied = false;
        try { copied = await JS.InvokeAsync<bool>("traceableReview.copyText", text); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug("Could not copy the text: {Message}", ex.Message);
        }
        copyNotice = copied ? $"{what} copied. Edit it to fit your venue's policy on AI use before you submit." : "Copying is not allowed here; select the text and copy it by hand.";
    }

    internal async Task PrintReport()
    {
        try { await JS.InvokeVoidAsync("traceableReview.print"); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug("Could not open the print dialog: {Message}", ex.Message);
        }
    }

    internal void CloseCitation()
    {
        if (openCitation is { } open) pendingFocus = CiteId(open.Field, open.Sentence, open.Reference);
        openCitation = null;
    }

    internal static string VerdictLabel(string? verdict) => AuBtechReviewAgent.CitationView.VerdictLabel(verdict);
    internal static string VerdictText(string? verdict) => AuBtechReviewAgent.CitationView.VerdictText(verdict);

    internal string? editKey;
    internal Guid editKeyFor;
    internal bool canEdit;
    internal bool linkCopied;

    internal async Task CopyLink()
    {
        try { linkCopied = await JS.InvokeAsync<bool>("traceableReview.copyLink"); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException) { linkCopied = false; }
    }
}
