using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The PRISMA 2020 for Abstracts checklist (Page et al., 2021, BMJ 372:n71, Box 2) for a systematic review's main.tex,
// written in code (issue #1030): its twelve items, the part of the abstract that gives each, and an honest status with
// its reason, as PrismaChecklist does for the full checklist. Only an abstract written to the frame (AbstractFrame,
// with its Methods heading) gets the table; an older or fallback abstract gets none, and PRISMA item 2 says so.
// Participants are not extracted, so item 7 is reported in part; the tool registers nothing, so item 12 is left to the
// authors, and funding is theirs when the run recorded none.
public sealed record AbstractChecklistFacts
{
    public string Title { get; init; } = "";
    public bool IsPilot { get; init; }
    public bool SearchDated { get; init; }
    public int IncludedStudies { get; init; }
    public bool Appraised { get; init; }
    public bool FundingDeclared { get; init; }
}

public static class AbstractChecklist
{
    public const string Caption = "PRISMA 2020 for Abstracts checklist";

    public static bool IsStructured(string? abstractText) => AbstractParts.Split(abstractText).Any(p => p.Heading == "Methods");

    public static IReadOnlyList<ChecklistRow> Rows(AbstractChecklistFacts f)
    {
        var R = ChecklistStatus.Reported;
        string In(string heading) => $"{heading} (Abstract)";
        bool studies = f.IncludedStudies > 0;
        var title = f.Title.Contains("systematic review", StringComparison.OrdinalIgnoreCase)
            ? new ChecklistRow("1", "Title", "Title", R)
            : new ChecklistRow("1", "Title", "Title", ChecklistStatus.InPart, f.IsPilot
                ? "the title names the report a pilot systematic search, because the search was too small"
                : "the title does not name the report a systematic review");
        return new List<ChecklistRow>
        {
            title,
            new("2", "Objectives", In("Objectives"), R),
            new("3", "Eligibility criteria", In("Methods"), R),
            f.SearchDated ? new("4", "Information sources", In("Methods"), R)
                          : new("4", "Information sources", In("Methods"), ChecklistStatus.InPart, "the day of the search was not recorded"),
            !studies ? new("5", "Risk of bias", In("Methods"), ChecklistStatus.NotApplicable, "no study was included")
                : f.Appraised ? new("5", "Risk of bias", In("Methods"), R)
                : new("5", "Risk of bias", In("Methods"), ChecklistStatus.NotDone, "no included study could be appraised"),
            new("6", "Synthesis of results (methods)", In("Methods"), R),
            studies ? new("7", "Included studies", In("Results"), ChecklistStatus.InPart, "the number of studies is given; the number of participants is not extracted")
                    : new("7", "Included studies", In("Results"), R),
            studies ? new("8", "Synthesis of results", In("Results"), R)
                    : new("8", "Synthesis of results", "", ChecklistStatus.NotApplicable, "no study was included"),
            new("9", "Limitations of evidence", In("Limitations"), R),
            new("10", "Interpretation", In("Interpretation"), R),
            f.FundingDeclared ? new("11", "Funding", In("Funding"), R)
                              : new("11", "Funding", In("Funding"), ChecklistStatus.Authors, "the run recorded no funding statement"),
            new("12", "Registration", In("Registration"), ChecklistStatus.Authors, "the tool does not register a review; the abstract says it was not registered"),
        };
    }

    public static string Latex(IReadOnlyList<ChecklistRow> rows, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead(Caption, label, @"\textbf{Item} & \textbf{Topic} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Topic)} & {(row.Where.Length == 0 ? "--" : escape(row.Where))} & {escape(PrismaChecklist.StatusText(row))}\\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "The checklist is written in code from what the abstract holds. The objectives, methods, counts, funding and registration are written in code from the run's record; "
            + "the background, findings, limitations and interpretation are written by the model and checked in code. Item numbers follow Page et al. (2021), The PRISMA 2020 statement, BMJ 372:n71, Box 2.";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }
}
