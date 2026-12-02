using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

/// <summary>What the PRISMA-S table needs to know of a run's search: which of its facts are on file. Filled in code from the ledger.</summary>
public sealed record PrismaSFacts
{
    public int Databases { get; init; }
    /// <summary>Searches of the databases (not look-ups of citation chaining), and how many of them have a day on file.</summary>
    public int Searches { get; init; }
    public int DatedSearches { get; init; }
    public bool StringsReviewed { get; init; }
    public bool ChainingRequested { get; init; }
    public int ChainingLookUps { get; init; }
    public bool SeedStep { get; init; }
    public int IdentifiedRecords { get; init; }
    /// <summary>True when the records per source add up to the counts of the flow diagram.</summary>
    public bool CountsAddUp { get; init; }
    /// <summary>The names of the appendix tables ("Table A.5"), or null when the paper has none.</summary>
    public string? SearchTable { get; init; }
    public string? CountsTable { get; init; }
    public string? SeedTable { get; init; }

    // The same rule as the day column of the search table: a day in the form yyyy-MM-dd at the start of the time.
    private static bool HasDay(string timestamp) =>
        timestamp.Length >= 10 && DateTime.TryParseExact(timestamp[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public static PrismaSFacts From(ReviewState state, string? searchTable, string? countsTable, string? seedTable)
    {
        var searches = state.SearchLogs.Where(l => !SearchStrategyTable.IsChaining(l)).ToList();
        var rows = SourceCounts.From(state);
        var s = state.Stats;
        return new()
        {
            Databases = searches.Select(l => l.SourceName).Distinct(StringComparer.Ordinal).Count(),
            Searches = searches.Count,
            DatedSearches = searches.Count(l => HasDay(l.Timestamp)),
            StringsReviewed = state.SearchStringsReviewed,
            ChainingRequested = state.CitationChainingRequested,
            ChainingLookUps = state.SearchLogs.Count(SearchStrategyTable.IsChaining),
            SeedStep = state.SeedChaining is { Seeds.Count: > 0 },
            IdentifiedRecords = s.TotalIdentified,
            CountsAddUp = rows.Sum(r => r.Returned) == s.TotalIdentified && rows.Sum(r => r.Duplicates) == s.DuplicatesRemoved
                && rows.Sum(r => r.OutsideYears) == s.OutsideDateRange && rows.Sum(r => r.OverCap) == s.CappedBeyondMaxResults,
            SearchTable = searchTable, CountsTable = countsTable, SeedTable = seedTable,
        };
    }
}

/// <summary>
/// The PRISMA-S checklist (Rethlefsen et al., 2021) for a systematic review's search, written in code like
/// <see cref="PrismaChecklist"/>: every item, where the paper reports it and an honest status. What the tool does not do in
/// an unattended run (a librarian's peer review of the search, study registries, contact with authors, browsing websites) is
/// marked so with the reason, never claimed.
/// </summary>
public static class PrismaSChecklist
{
    public const string Reference = "Rethlefsen, Kirtley, Waffenschmidt, Ayala, Moher, Page & Koffel (2021), PRISMA-S: an extension to the PRISMA statement for reporting literature searches in systematic reviews, Systematic Reviews 10, 39, doi:10.1186/s13643-020-01542-z";

    private const string Sources = "Information Sources (Methodology)";
    private const string Execution = "Search Execution (Methodology)";

    public static IReadOnlyList<ChecklistRow> Rows(PrismaSFacts f)
    {
        var R = ChecklistStatus.Reported;
        bool searched = f.Databases > 0;
        const string none = "no database was searched, so there is no search to report";
        string Tables(params string?[] names) => string.Join("; ", names.Where(n => !string.IsNullOrEmpty(n)));
        string where(string text, params string?[] tables) => Tables(new[] { text }.Concat(tables).ToArray());

        ChecklistRow Dated() => !searched ? new("13", "Dates of searches", "", ChecklistStatus.NotDone, none)
            : f.DatedSearches == f.Searches ? new("13", "Dates of searches", where(Execution, f.SearchTable), R, "the day of every search is in the search table")
            : new("13", "Dates of searches", where(Execution, f.SearchTable), ChecklistStatus.InPart,
                string.Create(CultureInfo.InvariantCulture, $"the ledger holds a day for {f.DatedSearches} of {f.Searches} searches"));

        ChecklistRow Citation()
        {
            string reported = where(Execution, f.CountsTable, f.SeedTable);
            if (f.ChainingLookUps > 0)
                return new("5", "Citation searching", reported, R, f.SeedStep ? "references and citations of the included studies, and a step from the most-cited seed studies" : "references and citations of the included studies");
            return f.ChainingRequested
                ? new("5", "Citation searching", Execution, ChecklistStatus.InPart, "citation chaining was switched on, but the ledger holds no look-up")
                : new("5", "Citation searching", Execution, ChecklistStatus.NotDone, "citation chaining was off for this run");
        }

        return new List<ChecklistRow>
        {
            searched ? new("1", "Database name", where(Sources, f.SearchTable), R, "each database is named with the interface the tool used, which is its API")
                     : new("1", "Database name", Sources, ChecklistStatus.NotDone, none),
            f.Databases > 1 ? new("2", "Multi-database searching", Sources, R, "each database was searched through its own interface, not through a platform that searches several at once")
                            : new("2", "Multi-database searching", "", ChecklistStatus.NotApplicable, "at most one database was searched"),
            new("3", "Study registries", "", ChecklistStatus.NotDone, "a systematic run searches databases only, not study registries"),
            new("4", "Online resources and browsing", "", ChecklistStatus.NotDone, "a systematic run does not browse websites or other online resources; the multivocal review does"),
            Citation(),
            new("6", "Contacts", "", ChecklistStatus.NotDone, "the tool does not contact authors, experts or manufacturers"),
            new("7", "Other methods", "", ChecklistStatus.NotDone, "the tool uses no search method besides databases and citation chaining"),
            searched ? new("8", "Full search strategies", where(Execution, f.SearchTable), R, "every string as sent to every database, with the day, is in the search table")
                     : new("8", "Full search strategies", Execution, ChecklistStatus.NotDone, none),
            searched ? new("9", "Limits and restrictions", where(Execution, f.SearchTable), R, "the cap per source, the years, the peer-review filter and any arXiv categories are named, or the note says none was set")
                     : new("9", "Limits and restrictions", Execution, ChecklistStatus.NotDone, none),
            searched ? new("10", "Search filters", where(Execution, f.SearchTable), R, "no validated search filter was used; the limits of item 9 are the only restrictions")
                     : new("10", "Search filters", Execution, ChecklistStatus.NotDone, none),
            new("11", "Prior search strategies", "", ChecklistStatus.NotApplicable, "the strings are written for each run from its question; none was taken from an earlier review"),
            new("12", "Updates", "", ChecklistStatus.NotApplicable, "the search was run once and not updated"),
            Dated(),
            new("14", "Peer review of the search", Execution, ChecklistStatus.NotDone, f.StringsReviewed
                ? "no librarian or information specialist checked the strings (PRESS); the model proposed the extra strings and a person approved or edited them before the run"
                : "no librarian or information specialist checked the strings (PRESS); the model proposed the extra strings and no person saw them before the run"),
            !searched ? new("15", "Total records", "", ChecklistStatus.NotDone, none)
                : f.CountsAddUp ? new("15", "Total records", where(FlowDiagram, f.CountsTable), R,
                    string.Create(CultureInfo.InvariantCulture, $"{f.IdentifiedRecords} records identified, shown for each source"))
                : new("15", "Total records", where(FlowDiagram, f.CountsTable), ChecklistStatus.InPart, "the records per source do not add up to the flow diagram"),
            !searched ? new("16", "Deduplication", "", ChecklistStatus.NotDone, none)
                : new("16", "Deduplication", where(Execution, f.CountsTable), R, "in code, by identifier, DOI and normalised title, with the first record kept and the count for each source"),
        };
    }

    private const string FlowDiagram = "PRISMA 2020 flow diagram in Characteristics of the Included Studies";

    /// <summary>The table in LaTeX with the label <paramref name="label"/>, all text escaped; the reference is in its note.</summary>
    public static string Latex(IReadOnlyList<ChecklistRow> rows, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead("PRISMA-S checklist for the search", label, @"\textbf{Item} & \textbf{Topic} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Topic)} & {(row.Where.Length == 0 ? "--" : PrismaChecklist.Link(escape(row.Where)))} & {escape(PrismaChecklist.StatusText(row))}\\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        string note = "The search is written in code, so this table is too. An item the tool does not carry out is marked as not done with the reason. "
            + "Item numbers and topics follow " + Reference + ".";
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }
}
