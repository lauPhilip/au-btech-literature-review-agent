using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

/// <summary>What the SWiM text and table need to know of a run's synthesis: which of its parts are on file. Filled in code from the ledger.</summary>
public sealed record SwimFacts
{
    public int Included { get; init; }
    /// <summary>The descriptive themes of the thematic coding; 0 when the run wrote a narrative synthesis from an outline instead.</summary>
    public int Themes { get; init; }
    public int CodedStudies { get; init; }
    public int Uncoded { get; init; }
    public bool HasSynthesisMethods { get; init; }
    public bool HasEvidenceMap { get; init; }
    public bool HasCertainty { get; init; }
    public bool HasEvidenceLimitations { get; init; }
    public bool HasReviewLimitations { get; init; }
    /// <summary>The names of the appendix tables ("Table A.2"), or null when the paper has none.</summary>
    public string? ExtractionTable { get; init; }
    public string? AppraisalTable { get; init; }

    /// <summary>
    /// The facts of a finished systematic review from its codebook and report, read the same way for main.tex, the Review
    /// output page and the API, so the three print the same SWiM text.
    /// </summary>
    public static SwimFacts ForReport(ThematicCodebook? book, PrismaReport report, int included, bool hasCertainty,
        string? extractionTable = null, string? appraisalTable = null) => new()
    {
        Included = included,
        Themes = book?.Themes.Count ?? 0,
        CodedStudies = book?.CodedStudies.Count() ?? 0,
        Uncoded = book?.Uncoded.Count ?? 0,
        HasSynthesisMethods = !string.IsNullOrWhiteSpace(report.SynthesisMethodsItem),
        HasEvidenceMap = book is { Themes.Count: > 0 } && (report.SynthesisSections?.Count ?? 0) > 0,
        HasCertainty = hasCertainty,
        HasEvidenceLimitations = !string.IsNullOrWhiteSpace(report.EvidenceLimitationsItem),
        HasReviewLimitations = !string.IsNullOrWhiteSpace(report.ReviewLimitationsItem),
        ExtractionTable = extractionTable, AppraisalTable = appraisalTable,
    };

    /// <summary>The SWiM methods text of a finished run, or null when the report has no synthesis methods for it to follow, as main.tex then has none.</summary>
    public static string? MethodsText(ThematicCodebook? book, PrismaReport report, int included, bool hasCertainty) =>
        string.IsNullOrWhiteSpace(report.SynthesisMethodsItem) ? null : SwimChecklist.Methods(ForReport(book, report, included, hasCertainty));

    public static SwimFacts From(ReviewState? state, int included, bool hasSynthesisMethods, bool hasEvidenceMap, bool hasCertainty,
        bool hasEvidenceLimitations, bool hasReviewLimitations, string? extractionTable, string? appraisalTable)
    {
        var book = state?.ThematicSynthesis;
        return new()
        {
            Included = included,
            Themes = book?.Themes.Count ?? 0,
            CodedStudies = book?.CodedStudies.Count() ?? 0,
            Uncoded = book?.Uncoded.Count ?? 0,
            HasSynthesisMethods = hasSynthesisMethods, HasEvidenceMap = hasEvidenceMap, HasCertainty = hasCertainty,
            HasEvidenceLimitations = hasEvidenceLimitations, HasReviewLimitations = hasReviewLimitations,
            ExtractionTable = extractionTable, AppraisalTable = appraisalTable,
        };
    }
}

/// <summary>
/// SWiM, Synthesis Without Meta-analysis (Campbell et al., 2020), for a systematic review that synthesises in words: the
/// methods text that names each of its nine items, and an appendix table that maps each item to where the paper reports it,
/// as <see cref="PrismaChecklist"/> does for PRISMA 2020. Both are written in code from the run, with the same honest
/// statuses: an item the tool does not carry out (a standardised metric, an investigation of heterogeneity) is said so.
/// </summary>
public static partial class SwimChecklist
{
    public const string Reference = "Campbell, McKenzie, Sowden, Katikireddi, Brennan, Ellis, Hartmann-Boyce, Ryan, Shepperd, Thomas, Welch & Thomson (2020), Synthesis without meta-analysis (SWiM) in systematic reviews: reporting guideline, BMJ 368, l6890, doi:10.1136/bmj.l6890";

    /// <summary>The heading of the methods text in main.tex, which the checklist names.</summary>
    public const string Heading = "Synthesis Reporting to SWiM";

    private const string Synthesis = "Results & Synthesis";
    private const string EvidenceMap = "Evidence Map of the Thematic Synthesis";

    public static IReadOnlyList<ChecklistRow> Rows(SwimFacts f)
    {
        var R = ChecklistStatus.Reported;
        string method = $"{Heading} (Methodology)";
        string Tables(params string?[] names) => string.Join("; ", names.Where(n => !string.IsNullOrEmpty(n)));
        bool themes = f.Themes > 0;
        string limits = Tables(f.HasEvidenceLimitations ? "Limitations of the Evidence (Discussion)" : null,
            f.HasReviewLimitations ? "Limitations of the Review Process (Discussion)" : null, "What This Review Did Not Assess (Methodology)");

        return new List<ChecklistRow>
        {
            themes ? new("1", "Grouping studies for synthesis", Tables(method, f.HasEvidenceMap ? EvidenceMap : null), R,
                    "studies are grouped by descriptive themes that come from the codes of their findings; the groups were not planned in the protocol, so none changed after it")
                   : new("1", "Grouping studies for synthesis", method, ChecklistStatus.InPart,
                    "the run has no coded themes; the studies are grouped by the themes of an outline step written by the model"),
            new("2", "Standardised metric and transformation methods", method, ChecklistStatus.NotDone,
                "no common metric was derived, so each finding stays a statement with its quote, with no effect size, direction of effect or transformation"),
            f.HasSynthesisMethods ? new("3", "Synthesis methods", Tables("Synthesis Methods (Methodology)", method), R,
                    themes ? "thematic synthesis after Thomas and Harden (2008), with no vote counting and no statistical test" : "a narrative synthesis, with no vote counting and no statistical test")
                : new("3", "Synthesis methods", "", ChecklistStatus.NotDone, "the run wrote no synthesis"),
            new("4", "Criteria used to prioritise results", method, ChecklistStatus.InPart,
                $"no result is ranked by size, direction or risk of bias; in a theme of more than {ReviewWriter.CiteEveryUpTo} studies the text rests on the studies that report its claims most directly, and the studies it does not cite are listed"),
            new("5", "Investigation of heterogeneity", Tables(method, "What This Review Did Not Assess (Methodology)"), ChecklistStatus.NotDone,
                "heterogeneity was not investigated; there was no subgroup analysis, meta-regression or other exploration of why results differ"),
            f.HasCertainty ? new("6", "Certainty of the evidence", Tables("Certainty of the Evidence (Methodology)", "Certainty of the Evidence for Each Answer (Results & Synthesis)"), R,
                    "rated in code for the answer to each research question, in the manner of GRADE")
                : new("6", "Certainty of the evidence", "", ChecklistStatus.NotDone, "the run rated no answers"),
            f.HasEvidenceMap ? new("7", "Data presentation methods", Tables(EvidenceMap, f.ExtractionTable, f.AppraisalTable), ChecklistStatus.InPart,
                    "an evidence map and tables of the studies; no forest, harvest or effect direction plot, since no effect was derived")
                : new("7", "Data presentation methods", Tables(f.ExtractionTable, f.AppraisalTable), ChecklistStatus.InPart, "tables of the studies only; the run has no themes to map"),
            f.HasSynthesisMethods ? new("8", "Reporting results", Tables(Synthesis, f.ExtractionTable), ChecklistStatus.InPart,
                    "the results are reported by theme with a citation for each statement; the findings of single studies are quotes, without effect estimates")
                : new("8", "Reporting results", Synthesis, ChecklistStatus.NotDone, "the run wrote no synthesis"),
            f.HasEvidenceLimitations || f.HasReviewLimitations ? new("9", "Limitations of the synthesis", limits, R)
                : new("9", "Limitations of the synthesis", limits, ChecklistStatus.InPart, "the run wrote no section on limitations; only the statement of what was not assessed is there"),
        };
    }

    /// <summary>The table in LaTeX with the label <paramref name="label"/>, all text escaped; the reference is in its note.</summary>
    public static string Latex(IReadOnlyList<ChecklistRow> rows, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead("SWiM items for the synthesis", label, @"\textbf{Item} & \textbf{What SWiM asks} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Topic)} & {(row.Where.Length == 0 ? "--" : PrismaChecklist.Link(escape(row.Where)))} & {escape(PrismaChecklist.StatusText(row))}\\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "The findings were synthesised in words, so SWiM applies in place of the statistical items of PRISMA 2020. The table is written in code from the run. "
            + "An item the tool does not carry out is marked as not done with the reason. Items follow " + Reference + ".";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }
}
