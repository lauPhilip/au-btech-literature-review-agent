using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The declarations every paper carries that the tool cannot know, written in code as placeholders for the authors
// (competing interests, author contributions, funding, the author line with ORCID iDs), the one it can (ethics: a
// review of published sources has no participants), and the statement on AI use in the shapes publishers ask for.
// Nothing here names the site's own department: whoever runs a review writes their own affiliation and funding. The
// responsibility line says who answers for the output and does not claim that anyone has checked it.
//
// Older versions wrote site-wide support statements into every run's report; they claimed the department's support for
// whoever ran the review, so a run that recorded one (or the old fallback that told the reader how to set a
// configuration value) shows the placeholder instead, and the run's own files are not changed. The statement on AI use
// comes in the three shapes publishers ask for, as a LaTeX appendix: Elsevier's separate declaration, an
// acknowledgement for IEEE and ACM, and a paragraph for the methods (Springer Nature, Wiley). The authors copy the one
// their venue wants; all text is escaped and written in code from the run.
public static class PaperDeclarations
{
    public const string ToComplete = "To be completed by the authors.";

    public const string AuthorLine = "Author names, affiliations and ORCID iDs (0000-0000-0000-0000): to be completed by the authors";

    public const string Responsibility = "The person who ran this review is responsible for checking this output and for how it is used.";

    public static readonly IReadOnlyList<string> OldSiteStatements = new[]
    {
        "This review was carried out at the Department of Business Development and Technology (BTECH), Aarhus University, which supported the work. The department had no role in choosing the studies, extracting their data or writing up the findings.",
        "This review was supported and conducted within the Department of Engineering & Technology at Aarhus University. The funders played no active role in specific automated screening study designs, live stream extraction cycles, or pipeline synthesis determinations.",
        "This review was supported and conducted within the Department of Engineering & Technology at Aarhus University, funded as part of the IT Vest institutional collaboration framework. The funders played no active role in specific automated screening study designs, live stream extraction cycles, or pipeline synthesis determinations.",
    };

    public static string Funding(string? recorded)
    {
        string text = (recorded ?? "").Trim();
        bool empty = text.Length == 0 || text == "Pending...";
        bool configHint = text.Contains("Report:SupportStatement", StringComparison.Ordinal)
            || text.StartsWith("No funding statement has been declared", StringComparison.Ordinal);
        bool siteWide = OldSiteStatements.Contains(text, StringComparer.Ordinal);
        return empty || configHint || siteWide ? ToComplete : text;
    }

    public static List<PaperSection> Placeholders() => new()
    {
        new(ReportHeadings.CompetingInterests, ToComplete + " Declare any financial or personal relationship that could be seen to influence the work, or state that there is none."),
        new(ReportHeadings.Ethics, "Not required; the review involved no human participants and used only published or publicly available sources."),
        new(ReportHeadings.Contributions, ToComplete + " Give each author's roles in the CRediT taxonomy, for example Conceptualization, Methodology, Investigation, Writing – original draft and Writing – review & editing."),
    };

    public static string PublisherVariantsLatex(string used, string purpose, string acknowledgement, string methods)
    {
        string elsevier = $"During the preparation of this work the authors used {used} in order to {purpose}. {Responsibility}";
        var variants = new (string Heading, string Where, string Text)[]
        {
            ("Declaration of generative AI and AI-assisted technologies in the manuscript preparation process",
                "Elsevier asks for this as a separate declaration before the references.", elsevier),
            ("Acknowledgments", "IEEE and ACM ask for the disclosure in the acknowledgements.", acknowledgement),
            ("Methods", "Springer Nature and Wiley ask for the disclosure in the methods section.", methods),
        };
        var latex = new StringBuilder();
        latex.AppendLine($@"\subsection*{{{ReportHeadings.AiStatements}}}");
        latex.AppendLine(PaperLatex.Escape("Publishers ask for the use of AI to be disclosed in different places. Each statement below is written in code from the run's record; copy the one your venue asks for, check it and edit it to fit."));
        foreach (var (heading, where, text) in variants)
        {
            latex.AppendLine(@"\paragraph{" + PaperLatex.Escape(heading) + "}");
            latex.AppendLine(@"\textit{" + PaperLatex.Escape(where) + @"} " + PaperLatex.Escape(text) + @"\par");
        }
        return latex.ToString();
    }
}
