using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The records per source (PRISMA-S items 15 and 16), counted in code from the search log and the list of records
// removed before screening: what each source returned, those removed with the reason, and those that went on. Every
// identified record is in exactly one bucket (duplicate, outside the years, over the cap or sent on), so a source's row
// adds up and the rows add up to the flow diagram. Rows follow the order in which a source first appears in the search
// log; citation chaining is a source of its own. No source searched means no table. "To screening" counts the records
// sent on; when the model call failed for some of them, the note says how many, so the total meets the flow diagram's
// screened count (#1144). A source is printed by the name a reader knows (SearchStrategyTable.ReaderName, #1164). A rapid
// run's records removed for their language get a "Not in English" column, which the table has only when some were (#1429).
public sealed record SourceCountRow(string Source, int Returned, int Duplicates, int OutsideYears, int OverCap, int OtherLanguage = 0)
{
    public int Removed => Duplicates + OutsideYears + OverCap + OtherLanguage;
    public int WentOn => Returned - Removed;
}

public static class SourceCounts
{
    public static IReadOnlyList<SourceCountRow> From(ReviewState state) =>
        state.SearchLogs.Select(l => l.SourceName).Distinct(StringComparer.Ordinal).Select(source => new SourceCountRow(
            source,
            state.SearchLogs.Where(l => l.SourceName == source).Sum(l => l.PapersFound),
            Removed(state, source, RemovedRecord.Duplicate),
            Removed(state, source, RemovedRecord.OutsideYearRange),
            Removed(state, source, RemovedRecord.OverCap),
            Removed(state, source, RemovedRecord.OtherLanguage))).ToList();

    private static int Removed(ReviewState state, string source, string reason) =>
        state.RemovedBeforeScreening.Count(r => r.Source == source && r.Reason == reason);

    public static string Latex(IReadOnlyList<SourceCountRow> rows, string label, Func<string, string> escape, int notScreened = 0)
    {
        if (rows.Count == 0) return "";
        string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        bool language = rows.Any(r => r.OtherLanguage > 0);
        string Language(int n) => language ? $" & {N(n)}" : "";
        var sb = new StringBuilder();
        sb.AppendLine(language ? @"\begin{tabularx}{\textwidth}{>{\hsize=1.6\hsize}Y r r r r r r}" : @"\begin{tabularx}{\textwidth}{>{\hsize=1.6\hsize}Y r r r r r}");
        sb.Append(PaperLatex.TableHead("Records per source before screening", label,
            @"\textbf{Source} & \textbf{Returned} & \textbf{Duplicates} & \textbf{Outside years}" + (language ? @" & \textbf{Not in English}" : "") + @" & \textbf{Over cap} & \textbf{To screening}"));
        foreach (var r in rows)
            sb.AppendLine($"{escape(SearchStrategyTable.ReaderName(r.Source))} & {N(r.Returned)} & {N(r.Duplicates)} & {N(r.OutsideYears)}{Language(r.OtherLanguage)} & {N(r.OverCap)} & {N(r.WentOn)}\\\\ \\addlinespace");
        sb.AppendLine(@"\midrule");
        sb.AppendLine($"All sources & {N(rows.Sum(r => r.Returned))} & {N(rows.Sum(r => r.Duplicates))} & {N(rows.Sum(r => r.OutsideYears))}{Language(rows.Sum(r => r.OtherLanguage))} & {N(rows.Sum(r => r.OverCap))} & {N(rows.Sum(r => r.WentOn))}\\\\");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "Returned counts the records a source gave for all its strings, each once. A record was a duplicate when an earlier record, from this or another source, "
            + "had the same identifier, the same DOI or the same title with punctuation and capitals ignored; the first record was kept. "
            + "Sources are taken in the order of the table. Each removed record is in the run ledger with its reason."
            + NotScreenedNote(rows.Sum(r => r.WentOn), notScreened);
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    private static string NotScreenedNote(int toScreening, int notScreened)
    {
        if (notScreened <= 0) return "";
        string n = notScreened.ToString(CultureInfo.InvariantCulture), screened = (toScreening - notScreened).ToString(CultureInfo.InvariantCulture);
        return notScreened == 1
            ? $" The model call failed for 1 of the records sent to screening, so it could not be screened, and {screened} records were screened."
            : $" The model call failed for {n} of the records sent to screening, so they could not be screened, and {screened} records were screened.";
    }
}
