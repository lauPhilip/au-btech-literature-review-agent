using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The PRISMA 2020 checklist (Page et al., 2021) for a systematic review's main.tex, written in code: every item and
// sub-item, the section, table or figure that reports it by name, and an honest status (done, done in part, not done,
// not applicable, or left to the authors) with its reason after a colon. An item the tool does not carry out is marked
// so with the reason, never claimed; an item only the authors can give is left to them.
//
// What the paper holds, as the checklist needs it (which optional parts are there, whether it is a pilot run, and the
// names of its appendix tables), is filled in code from the run's report and ledger (PrismaReviewEngine.Archive.cs).
// A structured abstract has its own table (AbstractChecklist, issue #1030), and item 2 points to it.
// The appendix table escapes all text and links a named table or figure to its label ("Table A.4" to tab:A.4), so the
// reader can follow the reference. Item 1 counts a title as naming a systematic review when it says "systematic review",
// "systematic literature review", "systematic scoping review" or "systematic mapping" (#1143); AbstractChecklist uses
// the same test. Item 20d points to the certainty table, which prints the sensitivity check of each answer (#1165).
// A closing part that could not be written, and whose place holds the sentence saying so, is not reported: item 23b is
// then not done, and 23d is in part or not done, with the part named (#1192). A rapid brief (Brief, #1448) names itself a
// rapid review, opens with a summary in place of an abstract and has gaps in place of a discussion, so items 1, 2 and
// 23a say so; the PRISMA-RR table before this one lists how it differs from a systematic review.
public enum ChecklistStatus { Reported, InPart, NotDone, NotApplicable, Authors }

public sealed record ChecklistRow(string Item, string Topic, string Where, ChecklistStatus Status, string Reason = "");

public sealed record PrismaChecklistFacts
{
    public string Title { get; init; } = "";
    public bool IsPilot { get; init; }
    public bool HasResearchQuestions { get; init; }
    public bool HasSynthesisMethods { get; init; }
    public bool HasCertainty { get; init; }
    public int IncludedStudies { get; init; }
    public bool HasEvidenceMap { get; init; }
    public string? ExtractionTable { get; init; }
    public string? AppraisalTable { get; init; }
    public string? SearchTable { get; init; }
    public bool HasProtocol { get; init; }
    public bool FundingDeclared { get; init; }
    public bool HasEvidenceLimitations { get; init; }
    public bool HasReviewLimitations { get; init; }
    public bool HasImplications { get; init; }
    public bool HasFutureResearch { get; init; }
    public bool EvidenceLimitationsUnwritten { get; init; }
    public bool ImplicationsUnwritten { get; init; }
    public bool FutureResearchUnwritten { get; init; }
    public string? AbstractTable { get; init; }
    public bool Brief { get; init; }
}

public static class PrismaChecklist
{
    private static readonly Regex SystematicName = new(
        @"\bsystematic\s+(?:(?:literature|scoping|mapping)\s+)?review\b|\bsystematic\s+map(?:ping)?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool NamesSystematicReview(string title) => SystematicName.IsMatch(title);

    private const string NoStatistics = "the findings were synthesised in words, without a meta-analysis";

    private const string EvidenceMap = ReportHeadings.EvidenceMap;
    private const string FlowDiagram = "PRISMA 2020 flow diagram";
    private const string CertaintyTable = ReportHeadings.CertaintyTable;
    private static readonly (string Name, string Label, string Kind)[] Linked =
    {
        (EvidenceMap, "tab:evidence-map", "Table"), (FlowDiagram, "fig:flow", "Figure"), (CertaintyTable, "tab:certainty", "Table"),
    };

    public static IReadOnlyList<ChecklistRow> Rows(PrismaChecklistFacts f)
    {
        var R = ChecklistStatus.Reported;
        string Method(string heading) => $"{heading} (Methodology)";
        string Discussion(string heading) => $"{heading} (Discussion)";
        string Declaration(string heading) => $"{heading} (Declarations)";
        string Tables(params string?[] names) => string.Join(", ", names.Where(n => !string.IsNullOrEmpty(n)));
        bool studies = f.IncludedStudies > 0;
        var none = new ChecklistRow("", "", "", ChecklistStatus.NotApplicable, "no study was included");
        ChecklistRow IfStudies(ChecklistRow row) => studies ? row : row with { Status = none.Status, Reason = none.Reason };
        string notAssessed = Method(MethodsSectionWriter.NotAssessedHeading);
        string certainty = Method(ReportHeadings.Certainty);
        var sensitivity = f.HasCertainty
            ? (ChecklistStatus.InPart, "a check of whether each answer holds without the weakest evidence, not a statistical sensitivity analysis")
            : (ChecklistStatus.NotDone, "no certainty rating, so no sensitivity check");

        var rows = new List<ChecklistRow>
        {
            NamesSystematicReview(f.Title)
                ? new("1", "Title", "Title", R)
                : f.IsPilot
                    ? new("1", "Title", "Line above the title", ChecklistStatus.InPart, "the line above the title names the report a pilot systematic search, not a systematic review, because the search was too small; the title names it so too")
                    : new("1", "Title", "Line above the title", ChecklistStatus.InPart, "the line above the title names the report a systematic review; the title itself does not"),
            f.AbstractTable != null ? new("2", "Abstract", Tables("Abstract", f.AbstractTable), R)
                                    : new("2", "Abstract", "Abstract", ChecklistStatus.InPart, "the abstract does not yet follow the PRISMA 2020 for Abstracts checklist"),
            new("3", "Rationale", "Rationale (Introduction)", R),
            new("4", "Objectives", f.HasResearchQuestions ? "Objectives (Introduction); " + ReportHeadings.ResearchQuestions + " (Methodology)" : "Objectives (Introduction)", R),
            new("5", "Eligibility criteria", Method(ReportHeadings.Eligibility), R),
            new("6", "Information sources", Method(ReportHeadings.Sources), R),
            new("7", "Search strategy", Tables(Method(ReportHeadings.Search), f.SearchTable), f.SearchTable != null ? R : ChecklistStatus.InPart,
                f.SearchTable != null ? "" : "no database was searched, so there is no search table"),
            new("8", "Selection process", Method(ReportHeadings.Selection), R),
            IfStudies(new("9", "Data collection process", Method(ReportHeadings.DataCollection), R)),
            IfStudies(new("10a", "Data items: outcomes", Method(ReportHeadings.DataCollection), ChecklistStatus.InPart,
                "up to three key findings per study are extracted with quotes; no outcomes were defined in advance")),
            IfStudies(new("10b", "Data items: other variables", Method(ReportHeadings.DataCollection), R)),
            IfStudies(new("11", "Study risk of bias assessment", Method(ReportHeadings.DataCollection), R)),
            new("12", "Effect measures", notAssessed, ChecklistStatus.NotDone, NoStatistics),
            f.HasSynthesisMethods ? new("13a", "Synthesis: which studies in each synthesis", Method(ReportHeadings.SynthesisMethods), R)
                                  : new("13a", "Synthesis: which studies in each synthesis", "", ChecklistStatus.NotDone, "the run wrote no synthesis"),
            new("13b", "Synthesis: preparing the data", notAssessed, ChecklistStatus.NotApplicable, "no statistics were prepared, so no data were converted or imputed"),
            f.HasEvidenceMap ? new("13c", "Synthesis: tabulating the results", EvidenceMap, R)
                             : new("13c", "Synthesis: tabulating the results", "", ChecklistStatus.NotDone, "the run has no themes to map"),
            f.HasSynthesisMethods ? new("13d", "Synthesis: methods", Tables(Method(ReportHeadings.SynthesisMethods), Method(SwimChecklist.Heading), notAssessed), R)
                                  : new("13d", "Synthesis: methods", notAssessed, ChecklistStatus.NotDone, "the run wrote no synthesis"),
            new("13e", "Synthesis: heterogeneity", notAssessed, ChecklistStatus.NotDone, NoStatistics),
            new("13f", "Synthesis: sensitivity analyses", f.HasCertainty ? certainty : notAssessed, sensitivity.Item1, sensitivity.Item2),
            new("14", "Reporting bias assessment", notAssessed, ChecklistStatus.NotDone, "the risk of bias due to missing results is not assessed"),
            f.HasCertainty ? new("15", "Certainty assessment", certainty, R)
                           : new("15", "Certainty assessment", "", ChecklistStatus.NotDone, "the run rated no answers"),
            new("16a", "Study selection", FlowDiagram + " in " + ReportHeadings.Studies, R),
            new("16b", "Excluded studies that seemed eligible", "screened.ris in the run archive", ChecklistStatus.InPart,
                "these studies are not singled out; screened.ris lists every screened record with its decision and reason"),
            IfStudies(new("17", "Study characteristics", Tables(ReportHeadings.Studies, "Table A.1", f.ExtractionTable), R)),
            IfStudies(f.AppraisalTable != null ? new("18", "Risk of bias in studies", f.AppraisalTable, R)
                                               : new("18", "Risk of bias in studies", "", ChecklistStatus.NotDone, "no study had an MMAT appraisal to show")),
            IfStudies(f.ExtractionTable != null
                ? new("19", "Results of individual studies", f.ExtractionTable, ChecklistStatus.InPart, "key findings with quotes; no summary statistics or effect estimates")
                : new("19", "Results of individual studies", "", ChecklistStatus.NotDone, "no data were extracted")),
            f.HasEvidenceMap ? new("20a", "Results of syntheses: contributing studies", ReportHeadings.Results + "; " + EvidenceMap, R)
                             : new("20a", "Results of syntheses: contributing studies", ReportHeadings.Results, ChecklistStatus.InPart, "the run has no themes to map"),
            new("20b", "Results of statistical syntheses", notAssessed, ChecklistStatus.NotDone, NoStatistics),
            new("20c", "Results: heterogeneity", notAssessed, ChecklistStatus.NotDone, NoStatistics),
            new("20d", "Results: sensitivity analyses", f.HasCertainty ? CertaintyTable + " (" + ReportHeadings.Results + ")" : notAssessed, sensitivity.Item1, sensitivity.Item2),
            new("21", "Reporting biases", notAssessed, ChecklistStatus.NotDone, "the risk of bias due to missing results is not assessed"),
            f.HasCertainty ? new("22", "Certainty of evidence", CertaintyTable + " (" + ReportHeadings.Results + "); Conclusion", R)
                           : new("22", "Certainty of evidence", "", ChecklistStatus.NotDone, "the run rated no answers"),
            new("23a", "Discussion: interpretation", Discussion(ReportHeadings.Interpretation), R),
            Optional("23b", "Discussion: limitations of the evidence", Discussion(ReportHeadings.EvidenceLimitations), f.HasEvidenceLimitations,
                f.EvidenceLimitationsUnwritten ? Unwritten("limitations of the evidence") : null),
            Optional("23c", "Discussion: limitations of the review", Discussion(ReportHeadings.ReviewLimitations), f.HasReviewLimitations),
            Implications(f, Tables(f.HasImplications ? Discussion(ReportHeadings.Implications) : null,
                f.HasFutureResearch ? Discussion(ReportHeadings.FutureResearch) : null)),
            new("24a", "Registration", Declaration(ReportHeadings.Registration), ChecklistStatus.Authors, "the tool does not register a review"),
            f.HasProtocol ? new("24b", "Protocol", Tables(Declaration(ReportHeadings.Registration), "protocol.md in the run archive"), R)
                          : new("24b", "Protocol", Declaration(ReportHeadings.Registration), ChecklistStatus.NotDone, "no protocol was recorded for this run"),
            f.HasProtocol ? new("24c", "Amendments to the protocol", Declaration(ReportHeadings.Registration), R)
                          : new("24c", "Amendments to the protocol", "", ChecklistStatus.NotDone, "no protocol was recorded for this run"),
            f.FundingDeclared ? new("25", "Support", Declaration(ReportHeadings.Funding), R)
                              : new("25", "Support", Declaration(ReportHeadings.Funding), ChecklistStatus.Authors, "the run recorded no funding statement"),
            new("26", "Competing interests", Declaration(ReportHeadings.CompetingInterests), ChecklistStatus.Authors, "only the authors can declare them"),
            new("27", "Availability of data, code and other materials", Declaration(ReportHeadings.Availability), R),
        };
        return f.Brief ? rows.Select(BriefRow).ToList() : rows;
    }

    private static ChecklistRow BriefRow(ChecklistRow row) => row.Item switch
    {
        "1" => new("1", "Title", "Line above the title", ChecklistStatus.InPart, "the line above the title names the report a rapid review, which shortens a systematic review's method (the PRISMA-RR table lists how)"),
        "2" => new("2", "Abstract", PaperLatex.BriefSummaryName, ChecklistStatus.InPart, "a rapid brief opens with a five-sentence summary, not a structured abstract"),
        "23a" => new("23a", "Discussion: interpretation", RapidBriefText.GapsHeading, ChecklistStatus.InPart, "a rapid brief has no discussion; the gaps in the evidence are written in code from the themes"),
        _ => row,
    };

    private static ChecklistRow Optional(string item, string topic, string where, bool present, string? missing = null) =>
        present ? new(item, topic, where, ChecklistStatus.Reported) : new(item, topic, "", ChecklistStatus.NotDone, missing ?? "the run wrote no such section");

    private static string Unwritten(string part) => $"the {part} could not be written, and the paper says so in its place";

    private static ChecklistRow Implications(PrismaChecklistFacts f, string where)
    {
        const string Item = "23d", Topic = "Discussion: implications";
        var gaps = new List<string>();
        if (f.ImplicationsUnwritten) gaps.Add(Unwritten("implications for practice and policy"));
        if (f.FutureResearchUnwritten) gaps.Add(Unwritten("directions for future research"));
        if (gaps.Count == 0) return Optional(Item, Topic, where, f.HasImplications || f.HasFutureResearch);
        return f.HasImplications || f.HasFutureResearch
            ? new(Item, Topic, where, ChecklistStatus.InPart, string.Join("; ", gaps))
            : new(Item, Topic, "", ChecklistStatus.NotDone, string.Join("; ", gaps));
    }

    public static string StatusText(ChecklistRow row)
    {
        string label = row.Status switch
        {
            ChecklistStatus.Reported => "Reported",
            ChecklistStatus.InPart => "In part",
            ChecklistStatus.NotDone => "Not done by the tool",
            ChecklistStatus.NotApplicable => "Not applicable",
            _ => "For the authors",
        };
        return string.IsNullOrEmpty(row.Reason) ? label : $"{label}: {row.Reason}";
    }

    public static string Latex(IReadOnlyList<ChecklistRow> rows, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead("PRISMA 2020 checklist", label, @"\textbf{Item} & \textbf{Topic} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Topic)} & {(row.Where.Length == 0 ? "--" : Link(escape(row.Where)))} & {escape(StatusText(row))}\\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "The checklist is written in code from what this paper holds. An item the tool does not carry out is marked as not done with the reason; "
            + "an item only the authors can give is left to them. Item numbers follow Page et al. (2021), The PRISMA 2020 statement, BMJ 372:n71.";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }

    internal static string Link(string where)
    {
        string linked = Regex.Replace(where, @"\bTable (A\.\d+)\b", @"Table~\ref{tab:$1}");
        foreach (var (name, label, kind) in Linked)
            linked = linked.Replace(name, $"{name} ({kind}~\\ref{{{label}}})", StringComparison.Ordinal);
        return linked;
    }
}
