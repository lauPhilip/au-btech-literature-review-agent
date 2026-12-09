using System;
using System.Collections.Generic;
using System.Text;

namespace AuBtechReviewAgent;

// The four items that PRISMA-LSR (Akl et al., 2024, BMJ 387:e079183) adds to PRISMA 2020 for a living systematic
// review (decision 0029, step L5). Each item gets where the paper reports it and an honest status, written in code from
// the ledger like the other checklists. L1, the living mode, is in the methods whenever the run has its plan. L2 and L3,
// the changes to the methods and to the studies since the last version, do not apply to a first version; an update
// reports them from the two ledgers, and an update whose previous ledger could not be read cannot report L2. L4 asks for
// the authors of each version and their roles: the version history names every version, its run and its manifest, but
// only the authors can name the people, so it is left to them. The same rows are a living run's extra self-check rows
// (PaperSelfCheck.PrismaLsr.cs) and its appendix table.
public sealed record PrismaLsrFacts
{
    public bool HasPlan { get; init; }
    public bool IsUpdate { get; init; }
    public bool EarlierLedgerRead { get; init; }
    public string MethodTable { get; init; } = "";
    public string HistoryTable { get; init; } = "";

    public static PrismaLsrFacts From(ReviewState state, bool earlierLedgerRead, string methodTable = "", string historyTable = "") => new()
    {
        HasPlan = state.Living != null,
        IsUpdate = state.LivingUpdate != null,
        EarlierLedgerRead = earlierLedgerRead,
        MethodTable = methodTable,
        HistoryTable = historyTable,
    };
}

public static class PrismaLsrChecklist
{
    public const string Reference = "Akl, Khabsa, Iannizzi, Piechotta, Kahale, Barker, McKenzie, Page & Skoetz (2024), Extension of the PRISMA 2020 statement for living systematic reviews (PRISMA-LSR): checklist and explanation, BMJ 387:e079183, doi:10.1136/bmj-2024-079183";

    public const string Caption = "PRISMA-LSR items for a living systematic review";

    public static IReadOnlyList<ChecklistRow> Rows(PrismaLsrFacts f)
    {
        var R = ChecklistStatus.Reported;
        string methods = LivingMethodText.Heading + " (Methods)";
        string history = f.HistoryTable.Length > 0 ? f.HistoryTable : "the version history table";
        return new List<ChecklistRow>
        {
            f.HasPlan
                ? new("L1", "Living mode", methods, R, "the planned search schedule, the triggers for a new version and the plan for retiring, as the protocol states them before the first search")
                : new("L1", "Living mode", "", ChecklistStatus.NotDone, "the ledger holds no living plan"),
            !f.IsUpdate
                ? new("L2", "Changes to the methods since the last version", "", ChecklistStatus.NotApplicable, "this is the first version")
                : f.EarlierLedgerRead
                    ? new("L2", "Changes to the methods since the last version", methods + (f.MethodTable.Length > 0 ? "; " + f.MethodTable : ""), R,
                        "each part of the method compared with the previous version, and whether a change was applied to earlier studies")
                    : new("L2", "Changes to the methods since the last version", "", ChecklistStatus.NotDone, "the previous version's ledger could not be read, so nothing was compared"),
            !f.IsUpdate
                ? new("L3", "Changes to the studies and results", "", ChecklistStatus.NotApplicable, "this is the first version")
                : new("L3", "Changes to the studies and results", LivingPaperText.ChangesHeading, R, "the studies added, carried over and removed as retracted, written in code from the ledgers"),
            new("L4", "Authors and roles for each version", history, ChecklistStatus.Authors,
                "the version history lists every version, its date, its run and its manifest; the authors add who worked on each version and their roles"),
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
        string note = "PRISMA-LSR adds these four items to PRISMA 2020 for a living review. The table is written in code from the run's record; "
            + "an item only the authors can give is left to them. The items follow " + Reference + ".";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }
}
