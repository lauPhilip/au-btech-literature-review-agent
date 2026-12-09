using System;
using System.Collections.Generic;
using System.IO;

namespace AuBtechReviewAgent;

// The parts of a living review's main.tex that come after its title (decision 0029, step L5), all written in code. The
// methods open with "Living mode": the plan (PRISMA-LSR item L1) and, in an update, the changes to the method since
// the previous version (item L2), compared with that version's ledger in parent/. The appendix gets the version history
// (item L4), the table of the method compared with the previous version, and the four PRISMA-LSR items with where each
// is reported. A run that is not a living review gets nothing, so other papers do not change.
public partial class PrismaReviewEngine
{
    private string LivingAppendix(Guid sessionId, ReviewState state, List<PaperSection> methods, ref int nextTable)
    {
        if (LivingPaperText.VersionOf(state) == null) return "";
        string folder = GetWorkspaceFolderPath(sessionId);
        var earlier = state.LivingUpdate != null ? ReadEarlierLedger(Path.Join(folder, LivingParent.Folder)) : null;
        methods.Insert(0, new PaperSection(LivingMethodText.Heading, LivingMethodText.Methods(state, earlier)));

        string historyTable = $"Table A.{nextTable}";
        string latex = LivingPaperText.HistoryLatex(state, LivingChain.Read(folder), $"tab:A.{nextTable++}", EscapeLatexText);
        string methodTable = "";
        if (state.LivingUpdate is { } update && earlier != null)
        {
            methodTable = $"Table A.{nextTable}";
            latex += LivingMethodText.Latex(LivingMethodText.Rows(earlier, state), update.ParentVersion, $"tab:A.{nextTable++}", EscapeLatexText);
        }
        var rows = PrismaLsrChecklist.Rows(PrismaLsrFacts.From(state, earlier != null, methodTable, historyTable));
        return latex + PrismaLsrChecklist.Latex(rows, $"tab:A.{nextTable++}", EscapeLatexText);
    }
}
