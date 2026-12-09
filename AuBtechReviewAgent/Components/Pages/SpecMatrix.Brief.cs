namespace AuBtechReviewAgent.Components.Pages;

// A rapid run's report page is its brief (decision 0021, #1443), laid out by the same output page as every review
// (ReportShell) and drawn by SpecMatrixBrief.razor in the order of the brief's main.tex: the summary on the front page,
// then the scope, the method box with the shortcut table, the findings, the evidence table, the gaps, the limitations
// and the declarations, then the full method and the included studies. Every part but the findings and the rationale
// is written in code by the same classes as main.tex (RapidSummaryText, RapidShortcutText, RapidEvidenceTable,
// RapidBriefText), so the page and the PDF say the same. A run whose ledger is not rapid gets the systematic page.
public partial class SpecMatrix
{
    internal AuBtechReviewAgent.ReviewState? briefState;

    internal bool IsBrief => briefState != null;

    internal static AuBtechReviewAgent.ReviewState? BriefOf(AuBtechReviewAgent.ReviewState? state) =>
        AuBtechReviewAgent.RapidProfile.IsRapid(state?.Method) ? state : null;

    internal string FrontAbstract(AuBtechReviewAgent.ReviewState? state, string abstractText) =>
        BriefOf(state) is { } brief
            ? AuBtechReviewAgent.RapidSummaryText.Summary(brief, report.AbstractItem, brief.ThematicSynthesis is { Themes.Count: > 0 } && report.SynthesisSections.Count > 0)
            : abstractText;
}
