using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AuBtechReviewAgent;

// The parts of a living review's main.tex that come after its title (decision 0029, step L5), all written in code. The
// methods open with "Living mode": the plan (PRISMA-LSR item L1) and, in an update, the changes to the method since
// the previous version (item L2), compared with that version's ledger in parent/. The appendix gets the version history
// (item L4), the table of the method compared with the previous version, and the four PRISMA-LSR items with where each
// is reported. A run that is not a living review gets nothing, so other papers do not change. A quiet update gets the
// short update note in place of the paper (QuietNoteFiles, LivingNoteText): its title is the previous version's, read
// from parent/ as data, with the new version, and its appendix holds the version history and the method compared.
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

    private List<(string Path, byte[] Content)> QuietNoteFiles(Guid sessionId, ReviewState state)
    {
        string folder = GetWorkspaceFolderPath(sessionId);
        string parent = Path.Join(folder, LivingParent.Folder);
        var earlier = ReadEarlierLedger(parent);
        var update = state.LivingUpdate!;
        int table = 1;
        string appendix = LivingPaperText.HistoryLatex(state, LivingChain.Read(folder), $"tab:A.{table++}", EscapeLatexText);
        if (earlier != null) appendix += LivingMethodText.Latex(LivingMethodText.Rows(earlier, state), update.ParentVersion, $"tab:A.{table++}", EscapeLatexText);
        var flow = PrismaFlowCounts.From(state);
        string flowLatex = "\\begin{figure}[H]\n\\centering\n" + PrismaFlowDiagram.ToTikz(flow)
            + "\\caption{PRISMA 2020 flow diagram of this update}\\label{fig:flow}\n\\end{figure}";
        var paper = new ReviewPaper
        {
            KindLabel = LivingNoteText.KindLabel,
            Title = LivingPaperText.Title(EarlierTitle(parent) ?? state.SearchQuery, update.Version),
            ProtocolHash = string.IsNullOrWhiteSpace(state.ProtocolHash) ? "not recorded" : state.ProtocolHash,
            GeneratedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture),
            Models = AiMarking.Clean(new[] { state.RunSettings?.Model, state.RunSettings?.FastModel, state.RunSettings?.SecondScreenerModel }),
            Abstract = LivingNoteText.Abstract(state),
            AppendixLatex = appendix,
            Living = new LivingVersionPart(update.Version, LivingPaperText.Strip(state, update.Version), new PaperSection(LivingNoteText.WhyHeading, "")),
        };
        var utf8 = new UTF8Encoding(false);
        return new List<(string Path, byte[] Content)>
        {
            ("main.tex", utf8.GetBytes(PaperLatex.BuildNote(paper, LivingNoteText.Sections(state, flowLatex)))),
            ("screened.ris", utf8.GetBytes(BibliographyExporter.ToScreenedRis(state.Phases.Screening, new Dictionary<string, int>()))),
        };
    }

    private static string? EarlierTitle(string parentFolder)
    {
        try
        {
            string path = Path.Join(parentFolder, "prisma-report.json");
            return File.Exists(path) ? JsonSerializer.Deserialize<PrismaReport>(File.ReadAllText(path))?.TitleItem is { Length: > 0 } title ? title : null : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }
}
