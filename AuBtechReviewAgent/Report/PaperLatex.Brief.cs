using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// Writes a rapid review's paper as a short brief (decision 0021, docs/roadmap/rapid-review.md; the shared report style,
// design/README.md, decision 0028): the same header, preamble and front page as every report, with the abstract named
// Summary and holding the five-sentence summary, then one column of Scope, "How this overview was made" (the method box
// with the shortcut table), Findings (at most three themes and the results' figures and tables), the evidence table, the
// gaps, the limitations and the declarations, then the references. Nothing on file is dropped: the full method, the
// flow diagram and charts, and the appendix tables follow the references in the appendix, so the brief itself stays
// two to four pages. The colours soft and line are the method box's, from design/tokens.json. Plain text is escaped and
// citations resolved by the same code as the full paper (Build), so a brief keeps every rule of main.tex. The appendix's
// method text and checklists are written for the full paper, so their pointers to its parts are turned into the brief's
// own (BriefPointers, #1448): the method is "Full method", the results are "Findings", the discussion's limitations are
// "Limitations", the introduction is "Scope" and the abstract is "Summary".
public static partial class PaperLatex
{
    public const string BriefSummaryName = "Summary";
    public const string ScopeHeading = "Scope";
    public const string FindingsHeading = "Findings";
    public const string EvidenceHeading = "Evidence table";
    public const string FullMethodHeading = "Full method";

    private static readonly (string Full, string Brief)[] Pointers =
    {
        ("(Methodology)", "(" + FullMethodHeading + ")"),
        (ReportHeadings.Results.Replace("&", @"\&", StringComparison.Ordinal), FindingsHeading),
        ("(Discussion)", "(Limitations)"),
        ("(Introduction)", "(" + ScopeHeading + ")"),
        ("(Abstract)", "(" + BriefSummaryName + ")"),
    };

    public static string BriefPointers(string appendixLatex) =>
        Pointers.Aggregate(appendixLatex, (tex, p) => tex.Replace(p.Full, p.Brief, StringComparison.Ordinal));

    private static string BuildBrief(ReviewPaper paper, RapidBrief brief)
    {
        var sb = new StringBuilder();
        var labels = new HashSet<string>(StringComparer.Ordinal);
        Header(sb, paper);
        Preamble(sb, paper);
        sb.AppendLine(@"\definecolor{soft}{HTML}{F6F8FB} % the method box's fill and rule (design/tokens.json)");
        sb.AppendLine(@"\definecolor{line}{HTML}{E3E8F0}");
        sb.AppendLine(@"\renewcommand{\abstractname}{" + BriefSummaryName + "}");
        sb.AppendLine(@"\begin{document}");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(paper.UnfinishedNotice))
        {
            sb.AppendLine(@"\noindent\fbox{\parbox{\dimexpr\linewidth-2\fboxsep-2\fboxrule}{\textbf{" + Escape(paper.UnfinishedNotice) + @"}}}\par\bigskip");
            sb.AppendLine();
        }
        FrontMatter(sb, paper);

        void Heading(string command, string heading)
        {
            string label = UniqueLabel(labels, "sec:" + Slug(heading));
            sb.AppendLine($"\\{command}{{{PaperLatex.Heading(heading)}}}\\label{{{label}}}");
            sb.AppendLine();
        }
        void Paragraph(string latex)
        {
            if (string.IsNullOrWhiteSpace(latex)) return;
            sb.AppendLine(latex.TrimEnd());
            sb.AppendLine();
        }
        void Section(string command, PaperSection section)
        {
            Heading(command, section.Heading);
            Paragraph(section.Latex ?? LinkTables(Prose(section.Text)));
        }

        Heading("section", ScopeHeading);
        Paragraph(Prose(brief.Scope));
        Paragraph(Prose(paper.Rationale));
        Heading("section", RapidShortcutText.Heading);
        Paragraph(brief.MethodBoxLatex);
        Heading("section", FindingsHeading);
        Paragraph(Prose(paper.ResultsText));
        foreach (var theme in paper.Themes) Section("subsection", theme);
        if (!string.IsNullOrWhiteSpace(paper.CoverageNote))
            Paragraph(@"\par\smallskip\noindent\textit{" + Escape(paper.CoverageNote) + "}");
        if (paper.Answers != null) Section("subsection", paper.Answers);
        foreach (var block in paper.ResultsLatex) Paragraph(block);
        if (!string.IsNullOrWhiteSpace(brief.EvidenceLatex))
        {
            Heading("section", EvidenceHeading);
            Paragraph(brief.EvidenceLatex);
        }
        if (paper.Conclusion != null) Section("section", paper.Conclusion);
        Heading("section", paper.DiscussionHeading);
        Paragraph(Prose(paper.Discussion));
        foreach (var note in paper.DiscussionNotes) Section("subsection", note);
        Heading("section", "Declarations");
        foreach (var declaration in paper.Declarations) Section("subsection", declaration);

        sb.AppendLine(@"\clearpage");
        sb.AppendLine($"\\begin{{thebibliography}}{{{new string('9', Math.Max(2, paper.References.Count.ToString(CultureInfo.InvariantCulture).Length))}}}");
        for (int i = 0; i < paper.References.Count; i++)
            sb.AppendLine($"\\bibitem{{ref{i + 1}}} {EscapeReference(paper.References[i])}");
        sb.AppendLine(@"\end{thebibliography}");
        sb.AppendLine();
        sb.AppendLine(@"\clearpage");
        int appendix = sb.Length;
        sb.AppendLine(@"\section*{Appendix}\label{sec:appendix}");
        sb.AppendLine(@"\setcounter{table}{0}");
        sb.AppendLine(@"\renewcommand{\thetable}{A.\arabic{table}}");
        sb.AppendLine(@"\renewcommand{\theHtable}{A.\arabic{table}} % hyperref's own name, so A.1 is not the same link as 0.1");
        sb.AppendLine();
        Heading("subsection*", FullMethodHeading);
        foreach (var section in paper.Methods) Section("subsubsection*", section);
        Heading("subsection*", paper.DataHeading);
        Paragraph(LinkTables(Prose(paper.DataText)));
        Paragraph(paper.DataLatex);
        sb.Append(paper.AppendixLatex);
        sb.AppendLine();
        sb.AppendLine(@"\end{document}");
        string tex = sb.ToString();
        return Resolve(tex[..appendix] + BriefPointers(tex[appendix..]), paper);
    }
}
