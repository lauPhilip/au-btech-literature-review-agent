using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The full search strategy per source (PRISMA 2020 item 7), as an appendix table written in code from the run's search
// log: every search string as it was sent to each database, the day, the records the database returned and whether the
// search worked. The note under the table says how each database's API receives the string (written from the request
// each class in Sources/ builds; a new source without an entry receives the string as it is), which limits applied (the
// per-source cap, the year range, which a search log marks as sent to the database or not, #1114, the peer-reviewed
// filter and the arXiv categories, #774, which ArxivSource.QueryUrl
// writes into the query as (all:string) AND (cat:a OR cat:b)), and where the answers are saved. Citation chaining is
// summarised in the note, since its look-ups are by DOI rather than by search string. No database searched means no
// table. A source is named as a reader knows it (Scopus, not "ScienceDirect API"), and when a source still short after
// the last string was searched again, a Round column marks those repeated rows 2 and the note says why (#1164).
public static class SearchStrategyTable
{
    public static readonly IReadOnlyDictionary<string, string> HowSent = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["arXiv API"] = "arXiv searched all fields for the string (search_query=all:)",
        ["ScienceDirect API"] = "Scopus searched all fields for the words of the string joined with AND, without the words and, or and not, which it reads as operators, and sorted the answer by relevance (query=ALL(), sort=relevancy)",
        ["IEEE Xplore API"] = "IEEE Xplore received the string as its query text (querytext)",
        ["OpenAlex"] = "OpenAlex received the string as its search parameter (search)",
        ["Semantic Scholar"] = "Semantic Scholar received the string as its relevance search (query)",
        ["Crossref"] = "Crossref received the string as a bibliographic query (query.bibliographic), limited to journal articles, proceedings articles and posted content",
    };

    public static readonly IReadOnlyDictionary<string, string> Printed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["arXiv API"] = "arXiv",
        ["ScienceDirect API"] = "Scopus",
        ["IEEE Xplore API"] = "IEEE Xplore",
    };

    public static string PrintedName(string source) => Printed.TryGetValue(source, out var name) ? name : source;

    public static IReadOnlyList<int> Rounds(IReadOnlyList<PlatformSearchLog> searches)
    {
        var seen = new Dictionary<(string, string), int>();
        return searches.Select(l => seen[(l.SourceName, l.QueryUsed.Trim())] = seen.GetValueOrDefault((l.SourceName, l.QueryUsed.Trim())) + 1).ToList();
    }

    public static bool IsChaining(PlatformSearchLog log) =>
        log.SourceName.EndsWith("(citation chaining)", StringComparison.Ordinal) || log.SourceName.EndsWith("(seed chaining)", StringComparison.Ordinal);

    public static string Latex(IReadOnlyList<PlatformSearchLog> logs, string label, Func<string, string> escape,
        int maxResultsPerSource, int searchStrings, int yearFrom = 0, int yearTo = 0, bool peerReviewOnly = false,
        IReadOnlyList<string>? arxivCategories = null)
    {
        var searches = logs.Where(l => !IsChaining(l)).ToList();
        if (searches.Count == 0) return "";
        var rounds = Rounds(searches);
        bool repeated = rounds.Any(r => r > 1);
        var sb = new StringBuilder();
        sb.AppendLine(repeated
            ? @"\begin{tabularx}{\textwidth}{>{\hsize=0.6\hsize}Y >{\hsize=1.9\hsize}Y c c r >{\hsize=0.5\hsize}Y}"
            : @"\begin{tabularx}{\textwidth}{>{\hsize=0.6\hsize}Y >{\hsize=1.9\hsize}Y c r >{\hsize=0.5\hsize}Y}");
        sb.Append(PaperLatex.TableHead("Search strategy per source", label, @"\textbf{Source} & \textbf{Search string as sent} & " + (repeated ? @"\textbf{Round} & " : "") + @"\textbf{Searched} & \textbf{Records} & \textbf{Status}"));
        for (int i = 0; i < searches.Count; i++)
        {
            var log = searches[i];
            string round = repeated ? rounds[i].ToString(CultureInfo.InvariantCulture) + " & " : "";
            sb.AppendLine($"{escape(PrintedName(log.SourceName))} & {escape(log.QueryUsed)} & {round}{Day(log.Timestamp)} & {log.PapersFound.ToString(CultureInfo.InvariantCulture)} & {Status(log)}\\\\ \\addlinespace");
        }
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape(Note(logs, maxResultsPerSource, searchStrings, yearFrom, yearTo, peerReviewOnly, arxivCategories)) + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    public static string Note(IReadOnlyList<PlatformSearchLog> logs, int maxResultsPerSource, int searchStrings, int yearFrom = 0, int yearTo = 0,
        bool peerReviewOnly = false, IReadOnlyList<string>? arxivCategories = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var searches = logs.Where(l => !IsChaining(l)).ToList();
        var parts = new List<string>();
        foreach (string source in searches.Select(l => l.SourceName).Distinct())
        {
            string how = HowSent.TryGetValue(source, out var known) ? known : $"{source} received the string as it is";
            if (source == "arXiv API" && arxivCategories is { Count: > 0 })
                how = $"arXiv searched all fields for the string, only in the subject categories {ArxivCategories.Natural(arxivCategories)} (search_query=all: AND cat:)";
            parts.Add(how + ". ");
        }
        if (maxResultsPerSource > 0)
        {
            parts.Add(string.Create(inv, $"Each search asked a source for the records it still needed to reach {maxResultsPerSource}, shared over the strings left. A source still short after the last string was searched again, string by string, with larger limits, and a record a source had already returned for a string was not counted again. A source was not searched once it had returned {maxResultsPerSource} distinct records that went on to screening. "));
        }
        if (Rounds(searches).Any(r => r > 1)) parts.Add("Round 2 marks those repeated searches. ");
        parts.Add(YearNote(searches, yearFrom, yearTo));
        if (peerReviewOnly) parts.Add("Records classified as not peer reviewed were removed before screening. ");
        if (searches.Any(l => l.FromCache)) parts.Add("Reused marks an answer taken from an earlier identical search. ");
        var chaining = logs.Where(IsChaining).ToList();
        if (chaining.Count > 0)
            parts.Add(string.Create(inv, $"Citation chaining looked up the references of and citations to {chaining.Count} included record{(chaining.Count == 1 ? "" : "s")} by DOI in OpenAlex ({chaining.Sum(l => l.PapersFound)} records returned); each look-up is in the run ledger. "));
        if (searches.Any(l => !string.IsNullOrEmpty(l.RawResponseFile)))
            parts.Add("The raw answer of every search is in SourceResponses/ in the run archive, with its SHA-256 fingerprint in the run ledger.");
        return string.Concat(parts).Trim();
    }

    private static string YearNote(IReadOnlyList<PlatformSearchLog> searches, int yearFrom, int yearTo)
    {
        if (yearFrom <= 0 || yearTo <= 0) return "No date, language or document-type filter was sent to the databases. ";
        var asked = searches.Where(l => l.YearsSent).Select(l => l.SourceName).Distinct().ToList();
        var notAsked = searches.Where(l => !l.YearsSent).Select(l => l.SourceName).Distinct().Except(asked).ToList();
        string range = string.Create(CultureInfo.InvariantCulture, $"{yearFrom}-{yearTo}");
        if (asked.Count == 0) return $"No filter was sent to the databases; records published outside {range} were removed after retrieval. ";
        string sent = notAsked.Count == 0 ? "every database searched" : string.Join(", ", asked.Select(PrintedName)) + ", and not to " + string.Join(", ", notAsked.Select(PrintedName));
        string scopus = asked.Contains("ScienceDirect API") ? " Scopus was asked for one year more, as it filters on the issue date." : "";
        return $"The publication years {range} were sent as a filter to {sent}.{scopus} Records outside {range} that still came back were removed after retrieval. ";
    }

    private static string Day(string timestamp) =>
        timestamp.Length >= 10 && DateTime.TryParseExact(timestamp[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? timestamp[..10] : "--";

    private static string Status(PlatformSearchLog log)
    {
        string status = log.Status.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) ? "Completed" : "Failed";
        return log.FromCache ? status + " (reused)" : status;
    }
}
