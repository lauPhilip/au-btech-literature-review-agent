using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The AMSTAR 2 table's text that main.tex and the report page share (#966): the sentence before the ROBIS domains and
// the note under the table. Also the Where column as the report page names the parts, since the page numbers and heads
// some parts differently from main.tex and does not show every appendix table. A part the page has under another name
// or number gets that name, a file in the run archive stays as it is, and a part the page does not show (such as the
// search strategy table) is marked "(in the downloadable paper)", so no pointer on the page leads to a part that is not
// there or to another table of the same number. The appendix tables the page shows ("Table A.2", "Table A.3") are
// passed in, null for one it has not.
public static partial class Amstar2Checklist
{
    public const string RobisIntro = "Each domain of ROBIS (Whiting et al., 2016) is answered in one sentence as this run stands; the tool does not rate its own concern.";

    public const string Note = "An asterisk marks a critical domain of AMSTAR 2. The table is written in code from the run's ledger, and a status is Yes only when the ledger shows the thing was done as AMSTAR 2 asks. "
        + "The tool gives no overall confidence rating: AMSTAR 2's authors advise against a score, and the tool does not judge its own review. Items follow " + Amstar + ", and the domains follow " + Robis + ".";

    public const string OnlyInPaper = " (in the downloadable paper)";

    public static string WhereOnPage(string where, string? extractionTable, string? appraisalTable)
    {
        var page = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Objectives (Introduction)"] = "Objectives (Introduction)",
            [ReportHeadings.Eligibility + " (Methodology)"] = ReportHeadings.Eligibility + " (Methodology)",
            [ReportHeadings.Search + " (Methodology)"] = ReportHeadings.Search + " (Methodology)",
            [ReportHeadings.Selection + " (Methodology)"] = ReportHeadings.SelectionOnPage + " (Methodology)",
            [ReportHeadings.DataCollection + " (Methodology)"] = ReportHeadings.DataCollection + " (Methodology)",
            [MethodsSectionWriter.NotAssessedHeading + " (Methodology)"] = MethodsSectionWriter.NotAssessedHeading + " (Methodology)",
            [ReportHeadings.Certainty + " (Methodology)"] = ReportHeadings.Certainty + " (Conclusion)",
            [ReportHeadings.CertaintyTable] = ReportHeadings.Certainty + " (Conclusion)",
            [ReportHeadings.Studies] = ReportHeadings.Studies,
            [ReportHeadings.EvidenceMap] = "Table 4.1",
            [ReportHeadings.ReviewLimitations + " (Discussion)"] = ReportHeadings.ReviewLimitations + " (Discussion)",
            [ReportHeadings.Registration + " (Declarations)"] = ReportHeadings.Registration + " (Declarations)",
            [ReportHeadings.Funding + " (Declarations)"] = ReportHeadings.Funding + " (Declarations)",
            [ReportHeadings.CompetingInterests + " (Declarations)"] = ReportHeadings.CompetingInterests + " (Declarations)",
            ["Table A.1"] = "Table A.1",
        };
        foreach (var table in new[] { extractionTable, appraisalTable })
            if (table != null) page[table] = table;

        var parts = where.Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(part =>
            page.TryGetValue(part, out var onPage) ? onPage
            : part.EndsWith(" in the run archive", StringComparison.Ordinal) ? part
            : part + OnlyInPaper);
        return string.Join("; ", parts.Distinct(StringComparer.Ordinal));
    }
}
