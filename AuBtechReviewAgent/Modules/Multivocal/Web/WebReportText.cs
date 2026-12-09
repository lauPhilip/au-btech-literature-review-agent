using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The words of the web report that code writes, never the model (AGENTS.md rule 2; docs/roadmap/grey-review.md, step
// W-5): the method, one paragraph per step, every number counted from the run's files (web-plan.json, web-search.json,
// web-pages.json, web-findings.json, web-themes.json and web-report.json), the line under the sources table, and the plain label of each kind of page (TavilySource.KindOf). The
// method says that the search engine's answers are not kept and why, that no quality score is given, and that a page's
// publication date is not known to the review, so each source is labelled with its kind and the date it was read.
public static class WebReportText
{
    public sealed record Parts(WebReviewPlan Plan, WebSearchFile Search, WebPagesFile Pages, WebFindingsFile Findings, WebThemesFile Themes, WebReportFile Report);

    public static IReadOnlyList<(string Heading, string Text)> Method(Parts p) => new[]
    {
        ("Search", Search(p)),
        ("Screening", Screening(p.Search)),
        ("Reading the pages", Reading(p.Pages)),
        ("Findings and themes", FindingsAndThemes(p)),
        ("Writing and checking", Checking(p.Report)),
    };

    public static string Search(Parts p)
    {
        int strings = p.Search.Searches.Count;
        int failed = p.Search.Searches.Count(s => s.Error != null);
        int returned = p.Search.Searches.Sum(s => s.Returned);
        string sites = p.Plan.Sites.Count == 0 ? "the whole web" : "only " + string.Join(", ", p.Plan.Sites);
        string left = p.Plan.ExcludedSites.Count == 0 ? "" : $", leaving out {string.Join(", ", p.Plan.ExcludedSites)}";
        return $"On {Day(p.Search.SearchedUtc)}, the question was searched on {sites}{left} with the Tavily search API at basic depth, " +
               $"using {Count(strings, "search string")} listed in the protocol, pages changed {WebProtocolText.Dates(p.Plan)}, and at most {p.Plan.Results} hits a string. " +
               $"The searches returned {Count(returned, "hit")}, {p.Search.Hits.Count} after duplicates were merged by their address" +
               (failed > 0 ? $"; {Count(failed, "search")} failed and {(failed == 1 ? "is" : "are")} recorded with the reason. " : ". ") +
               "Tavily's terms forbid keeping its answers, so only the address of each hit was kept; titles and snippets were used to screen and then dropped.";
    }

    public static string Screening(WebSearchFile search)
    {
        int included = search.Count(WebHit.Included), excluded = search.Count(WebHit.Excluded), not = search.Count(WebHit.NotScreened);
        string by = search.ScreeningModel.Length > 0 ? $" by {search.ScreeningModel}" : "";
        return $"Each hit was screened once against the question{by}, from its title and the search engine's snippet. " +
               $"{Capital(Count(included, "hit"))} {(included == 1 ? "was" : "were")} included and {excluded} excluded, each with its reason on file" +
               (not > 0 ? $"; {not} could not be screened." : ".");
    }

    public static string Reading(WebPagesFile pages)
    {
        int read = pages.Pages.Count(x => x.NotKept == null);
        int notRead = pages.Pages.Count - read;
        return $"The included pages were read politely, robots.txt first and each site paced, and the readable text of {read} of {pages.Pages.Count} was kept as a snapshot with its SHA-256" +
               (notRead == 1 ? "; 1 could not be read, with the reason on file. " : notRead > 1 ? $"; {notRead} could not be read, each with the reason on file. " : ". ") +
               "No quality score is given and no source is left out for one. The date a page was published is not known to the review, so each source is labelled with its kind, read from its address, and the date it was read.";
    }

    public static string FindingsAndThemes(Parts p)
    {
        int failed = p.Findings.Pages.Count(x => x.Error != null);
        string by = p.Findings.Model.Length > 0 ? $" ({p.Findings.Model})" : "";
        return $"The model{by} listed what each snapshot says about the question, each finding with a quote copied from the page. " +
               $"Code looked up every quote in the snapshot: {Count(p.Findings.Kept, "finding")} kept their quote and {p.Findings.RejectedCount} {(p.Findings.RejectedCount == 1 ? "was" : "were")} rejected" +
               (failed > 0 ? $", and {Count(failed, "page")} gave no answer the review could use. " : ". ") +
               $"The kept findings were grouped into {Count(p.Themes.Themes.Count, "theme")}; {Count(p.Themes.Unplaced.Count, "finding")} fit no theme. " +
               $"The {Count(p.Report.Sources.Count, "page")} behind the themes are the sources of this report.";
    }

    public static string Checking(WebReportFile report)
    {
        string by = report.Model.Length > 0 ? $" by {report.Model}" : "";
        string written = $"The summary and the paragraph on each theme were written{by} from the kept findings only. ";
        if (report.Steps is not { } steps || report.Checks is not { } final) return written + "No citation was written, so none was checked.";
        string first = $"Every citation was then checked against the snapshot of the page it cites, a verdict counting only with a quote found word for word in the page. " +
                       $"The first check went over {Count(steps.FirstChecked, "citation")}: {steps.FirstSupported} supported, {steps.FirstPartiallySupported} partly supported and {steps.FirstChecked - steps.FirstSupported - steps.FirstPartiallySupported} not supported or not checkable. ";
        string repair = !steps.RepairRan ? "None needed a repair. "
            : $"Those not supported were repaired once: {Count(steps.Rewritten, "sentence")} rewritten from the page, {Count(steps.Dropped, "citation")} dropped, and {steps.Removed} still not supported removed. ";
        return written + first + repair +
               $"The report keeps {Count(final.Checked, "citation")}: {final.Supported} supported, {final.PartiallySupported} partly supported, and {final.Checked - final.Supported - final.PartiallySupported} that could not be confirmed, each marked where it stands.";
    }

    public static string SourcesNote(WebReportFile report) =>
        $"{Capital(Count(report.Sources.Count, "page"))}, numbered in the order the review read them. The kind is read from the address in code; the date is when the review read the page. Every page's text is kept in the run archive with its SHA-256.";

    public static string KindLabel(string kind) => kind switch
    {
        "" or "blogs" => "blog or other web page",
        "code" => "code repository",
        "qa" => "forum or Q&A",
        "white-papers" => "report (PDF)",
        _ => kind,
    };

    private static string Day(DateTime utc) => utc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : noun.EndsWith("h", StringComparison.Ordinal) ? "es" : "s")}";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
