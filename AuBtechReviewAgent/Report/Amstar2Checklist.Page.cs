using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The AMSTAR 2 table's text that main.tex and the report page share (issue #966), and its Where column as the report page
/// names the parts: the page numbers and heads some parts differently from main.tex and does not show every appendix table.
/// </summary>
public static partial class Amstar2Checklist
{
    /// <summary>The sentence before the four ROBIS domains.</summary>
    public const string RobisIntro = "Each domain of ROBIS (Whiting et al., 2016) is answered in one sentence as this run stands; the tool does not rate its own concern.";

    /// <summary>The note under the table.</summary>
    public const string Note = "An asterisk marks a critical domain of AMSTAR 2. The table is written in code from the run's ledger, and a status is Yes only when the ledger shows the thing was done as AMSTAR 2 asks. "
        + "The tool gives no overall confidence rating: AMSTAR 2's authors advise against a score, and the tool does not judge its own review. Items follow " + Amstar + ", and the domains follow " + Robis + ".";

    /// <summary>What a part of the Where column that only the downloadable paper has is followed by on the report page.</summary>
    public const string OnlyInPaper = " (in the downloadable paper)";

    /// <summary>
    /// A row's Where column as the report page names the parts. A part the page has under another name or number gets that
    /// name; a file in the run archive stays as it is; a part the page does not show, such as the search strategy table, is
    /// marked <see cref="OnlyInPaper"/>, so no pointer on the page leads to a part that is not there or to another table of
    /// the same number. <paramref name="extractionTable"/> and <paramref name="appraisalTable"/> are the appendix tables the
    /// page shows ("Table A.2", "Table A.3"), null for one it has not.
    /// </summary>
    public static string WhereOnPage(string where, string? extractionTable, string? appraisalTable)
    {
        var page = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Objectives (Introduction)"] = "Objectives (Introduction)",
            ["Eligibility Criteria (Methodology)"] = "Eligibility Criteria (Methodology)",
            ["Search Execution (Methodology)"] = "Search Execution (Methodology)",
            ["Selection Automation (Methodology)"] = "Selection Process (Methodology)",
            ["Data Collection and Quality Appraisal (Methodology)"] = "Data Collection and Quality Appraisal (Methodology)",
            [MethodsSectionWriter.NotAssessedHeading + " (Methodology)"] = MethodsSectionWriter.NotAssessedHeading + " (Methodology)",
            ["Certainty of the Evidence (Methodology)"] = "Certainty of the Evidence (Conclusion)",
            ["Certainty of the Evidence for Each Answer"] = "Certainty of the Evidence (Conclusion)",
            ["Characteristics of the Included Studies"] = "Characteristics of the Included Studies",
            ["Evidence Map of the Thematic Synthesis"] = "Table 4.1",
            ["Limitations of the Review Process (Discussion)"] = "Limitations of the Review Process (Discussion)",
            ["Registration and Protocol (Declarations)"] = "Registration and Protocol (Declarations)",
            ["Support & Funding (Declarations)"] = "Support & Funding (Declarations)",
            ["Competing Interests (Declarations)"] = "Competing Interests (Declarations)",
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
