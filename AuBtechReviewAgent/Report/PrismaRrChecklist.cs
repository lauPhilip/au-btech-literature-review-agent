using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The six items that the interim reporting guidance for rapid reviews (PRISMA-RR; Stevens et al., 2024) adds to PRISMA
// 2020, for a rapid run's brief (decision 0021, #1443). Each item gets where the brief reports it and an honest status,
// written in code from the ledger like the other checklists: the planned decision point is the kappa fallback of the
// targeted second screening, which the protocol states before the search (item 1); the differences from a systematic
// review are the rows of the shortcut table (item 2). The form asks who the overview is for (item 3, #1460, optional): when
// it is given, the scope says so and the item is in part reported, since only the authors know whether those people took
// part and at which stages; when it is not, the item is not done. Only the authors can name themselves, a contact and the people they thank (items 4 and 5); those are marked so, never
// claimed. Item 6 is reported: the front page says the brief has not been peer reviewed. The same rows are the rapid
// run's extra self-check rows (PaperSelfCheck.PrismaRr.cs) and its appendix table.
public sealed record PrismaRrFacts
{
    public bool ScreeningOnFile { get; init; }
    public bool EveryRecordTwice { get; init; }
    public double? AuditKappa { get; init; }
    public int Shortcuts { get; init; }
    public bool AudienceGiven { get; init; }

    public static PrismaRrFacts From(ReviewState state) => new()
    {
        ScreeningOnFile = state.TargetedScreening != null,
        EveryRecordTwice = state.TargetedScreening?.EveryRecordTwice == true,
        AuditKappa = state.TargetedScreening?.AuditKappa,
        Shortcuts = RapidShortcutText.Rows(state).Count,
        AudienceGiven = !string.IsNullOrWhiteSpace(state.Audience),
    };
}

public static class PrismaRrChecklist
{
    public const string Reference = "Stevens, Hersi, Garritty, Hartling, Shea, Stewart, Welch & Tricco (2024), Rapid review method series: interim guidance for the reporting of rapid reviews, BMJ Evidence-Based Medicine, doi:10.1136/bmjebm-2024-112899";

    public const string Caption = "PRISMA-RR items for a rapid review";

    public const string MethodBox = RapidShortcutText.Heading;

    public const string FrontPage = "Article info (front page)";

    public static IReadOnlyList<ChecklistRow> Rows(PrismaRrFacts f)
    {
        var R = ChecklistStatus.Reported;
        string fallback = f.EveryRecordTwice ? "it fired, so every record was screened twice" : f.AuditKappa is double k
            ? "it did not fire: the audit's kappa was " + k.ToString("0.00", CultureInfo.InvariantCulture)
            : "it did not fire";
        return new List<ChecklistRow>
        {
            f.ScreeningOnFile
                ? new("RR1", "Decisions planned in advance", MethodBox + "; " + ReportHeadings.Selection + " (" + PaperLatex.FullMethodHeading + ")", R,
                    "the one adaptive rule, full dual screening when the audit's kappa is below " + RapidProfile.KappaForSingleScreening.ToString("0.0", CultureInfo.InvariantCulture) +
                    ", is in the protocol before the search; " + fallback)
                : new("RR1", "Decisions planned in advance", MethodBox, ChecklistStatus.InPart,
                    "the rule is in the protocol, but the ledger holds no record of the targeted second screening"),
            f.Shortcuts > 0
                ? new("RR2", "How the review differs from a systematic review", MethodBox, R,
                    $"the shortcut table names {f.Shortcuts} {(f.Shortcuts == 1 ? "shortcut" : "shortcuts")}, what this run did and the bias each may bring")
                : new("RR2", "How the review differs from a systematic review", "", ChecklistStatus.NotDone, "the brief has no shortcut table"),
            f.AudienceGiven
                ? new("RR3", "Involvement of knowledge users", PaperLatex.ScopeHeading, ChecklistStatus.InPart,
                    "the scope names who the overview is for, as the reviewer stated it; whether they took part, and at which stages, only the authors can add")
                : new("RR3", "Involvement of knowledge users", "", ChecklistStatus.NotDone,
                    "the reviewer did not say who the overview is for, and the tool cannot know whether they took part; the authors can add it"),
            new("RR4", "Authorship and a corresponding author", ReportHeadings.Contributions + " (Declarations)", ChecklistStatus.Authors,
                "the authors name themselves and give a contact"),
            new("RR5", "Acknowledgements", "", ChecklistStatus.Authors, "only the authors know who helped without being an author"),
            new("RR6", "Peer review", FrontPage, R, "the brief says it has not been peer reviewed"),
        };
    }

    public static string Latex(IReadOnlyList<ChecklistRow> rows, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead(Caption, label, @"\textbf{Item} & \textbf{Topic} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Topic)} & {(row.Where.Length == 0 ? "--" : PrismaChecklist.Link(escape(row.Where)))} & {escape(PrismaChecklist.StatusText(row))}\\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "PRISMA-RR adds these six items to PRISMA 2020 for a rapid review. The table is written in code from the run's record; "
            + "an item only the authors can give is left to them. The items follow " + Reference + ".";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }
}
