using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The appendix table of what RAISE (Responsible use of AI in evidence SynthEsis) and the 2025 joint position statement
// of Cochrane, the Campbell Collaboration, JBI and the Collaboration for Environmental Evidence expect of evidence
// synthesists, against where this paper reports it. Written in code with the same honest statuses as PrismaChecklist: a
// point the tool does not meet is marked so, and a point only the authors can meet is left to them. The facts it needs
// are filled in code from the ledger: whether the call log (llm-calls.json) gives a day for at least one step, so the
// statement can name the dates, and Cohen's kappa of the two screenings (null when the run did not screen twice). All
// text in the LaTeX table is escaped; the references and the one optional sentence on PRISMA-trAIce are in its note.
public sealed record RaiseFacts
{
    public bool ToolVersionKnown { get; init; }
    public bool ModelKnown { get; init; }
    public bool CallsRecorded { get; init; }
    public bool HumanScreeningChecked { get; init; }
    public int HumanReviewed { get; init; }
    public int HumanOverrides { get; init; }
    public string? BlindSample { get; init; }
    public double? ScreeningKappa { get; init; }
    public int CitationsChecked { get; init; }
    public bool HasProtocol { get; init; }
    public bool HasReviewLimitations { get; init; }

    public static RaiseFacts From(ReviewState state, int datedSteps, bool hasProtocol, bool hasReviewLimitations) => new()
    {
        ToolVersionKnown = !string.IsNullOrWhiteSpace(state.RunSettings?.AppVersion),
        ModelKnown = !string.IsNullOrWhiteSpace(state.RunSettings?.Model),
        CallsRecorded = datedSteps > 0,
        HumanScreeningChecked = AiUseOversight.HumanChecked(state),
        HumanReviewed = state.Stats.HumanReviewed,
        HumanOverrides = state.Stats.HumanOverrides,
        BlindSample = BlindSampleText.Amstar(state.BlindSample),
        ScreeningKappa = state.Stats.DualScreened > 0 ? state.Stats.ScreeningKappa : null,
        CitationsChecked = state.Stats.CitationsChecked,
        HasProtocol = hasProtocol,
        HasReviewLimitations = hasReviewLimitations,
    };
}

public static class RaiseChecklist
{
    public const string Raise = "RAISE working group, Responsible use of AI in evidence SynthEsis (RAISE) 1: recommendations for practice, Open Science Framework, 2025, doi:10.17605/OSF.IO/FWAUD";
    public const string PositionStatement = "Flemyng, Noel-Storr, Macura, Gartlehner, Thomas, Meerpohl, Jordan, Minx, Eisele-Metzger, Hamel, Jemioło, Porritt & Grainger (2025), Position statement on artificial intelligence (AI) use in evidence synthesis across Cochrane, the Campbell Collaboration, JBI, and the Collaboration for Environmental Evidence 2025, JBI Evidence Synthesis 23(11), 2162–2166, doi:10.11124/JBIES-25-00480";

    private const string Statement = ReportHeadings.AiUse + " (Declarations)";

    public static IReadOnlyList<ChecklistRow> Rows(RaiseFacts f)
    {
        var R = ChecklistStatus.Reported;
        string withLimits = f.HasReviewLimitations ? Statement + "; " + ReportHeadings.ReviewLimitations + " (Discussion)" : Statement;
        var named = new List<string>();
        if (!f.ToolVersionKnown) named.Add("the tool's version");
        if (!f.ModelKnown) named.Add("the model's name");
        if (!f.CallsRecorded) named.Add("the days and steps of its calls");
        var gaps = new List<string>();
        if (f.ScreeningKappa == null) gaps.Add("no agreement figure, because the run did not screen every record twice");
        if (f.CitationsChecked == 0) gaps.Add("no citation was checked");

        return new List<ChecklistRow>
        {
            new("1", "Authors remain responsible for the synthesis", Statement, ChecklistStatus.Authors, "the paper says who is responsible; only the authors can accept it"),
            new("2", "Assess the tool's own evaluations", "", ChecklistStatus.Authors, "the paper reports what this run measured; the authors judge whether the tool performs as claimed"),
            new("3", "Justify the use of AI for this review", Statement + "; " + ReportHeadings.CitationCheck + " (Methodology)", ChecklistStatus.InPart,
                "the checks of this run are reported; whether AI use suits this review is for the authors to argue"),
            f.BlindSample != null
                ? new("4", "Keep human oversight", Statement + "; " + ReportHeadings.Selection + " (Methodology)", ChecklistStatus.InPart,
                    f.BlindSample + (f.HumanScreeningChecked ? $"; a person checked {f.HumanReviewed} screening decisions and changed {f.HumanOverrides}" : "") + "; no person checked the other steps inside the tool")
            : f.HumanScreeningChecked
                ? new("4", "Keep human oversight", Statement + "; " + ReportHeadings.HumanReview + " (Discussion)", ChecklistStatus.InPart,
                    $"a person checked {f.HumanReviewed} screening decisions and changed {f.HumanOverrides}; no person checked the other steps inside the tool")
                : new("4", "Keep human oversight", Statement, ChecklistStatus.NotDone,
                    "no person checked any step inside the tool; the human screening check is optional and an API run never has it"),
            new("5", "Declare AI use that makes or suggests judgments", Statement + "; " + ReportHeadings.Selection + " (Methodology)", R),
            named.Count == 0 ? new("6", "Name the tools, models, versions and dates", Statement, R)
                : new("6", "Name the tools, models, versions and dates", Statement, ChecklistStatus.InPart, "the run did not record " + string.Join(" or ", named)),
            new("7", "State the purpose, the steps affected and how AI was used", Statement + "; " + ReportHeadings.DataCollection + " (Methodology)", R),
            gaps.Count == 0 ? new("8", "Validate and verify the AI output", Statement + "; " + ReportHeadings.CitationCheck + " (Methodology)", R)
                : new("8", "Validate and verify the AI output", Statement + "; " + ReportHeadings.CitationCheck + " (Methodology)", ChecklistStatus.InPart, string.Join("; ", gaps)),
            new("9", "Share prompts, outputs, data and code", ReportHeadings.Availability + " (Declarations)", ChecklistStatus.InPart,
                "the archive holds every model answer and a fingerprint of each prompt, and the code is open; the prompts themselves are in the code, not in the archive"),
            new("10", "Declare interests in the tool and its funding", ReportHeadings.CompetingInterests + " (Declarations)", ChecklistStatus.Authors, "only the authors can declare them"),
            new("11", "Report the limits and biases of AI and their likely effect", withLimits, R),
            new("12", "Follow ethical, legal and regulatory standards", Statement, ChecklistStatus.InPart,
                "text from sources is treated as data, and a shared deposit keeps only papers with an open licence; copyright, privacy and journal rules are for the authors"),
            f.HasProtocol ? new("13", "Decide on AI use at the protocol stage", ReportHeadings.Registration + " (Declarations)", R)
                          : new("13", "Decide on AI use at the protocol stage", ReportHeadings.Registration + " (Declarations)", ChecklistStatus.NotDone, "no protocol was recorded for this run"),
        };
    }

    public static string Latex(IReadOnlyList<ChecklistRow> rows, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead("RAISE points for evidence synthesists", label, @"\textbf{Point} & \textbf{What RAISE expects} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Topic)} & {(row.Where.Length == 0 ? "--" : escape(row.Where))} & {escape(PrismaChecklist.StatusText(row))}\\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "The points are written in code from what this paper holds, in the order of the position statement (" + PositionStatement + ") and of RAISE (" + Raise + "). "
            + "A point the tool does not meet is marked as not done with the reason; a point only the authors can meet is left to them. "
            + "The reporting guideline PRISMA-trAIce (JMIR AI, 2025) asks for similar details of AI use, but the PRISMA Executive does not endorse it, so this table follows RAISE.";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }
}
