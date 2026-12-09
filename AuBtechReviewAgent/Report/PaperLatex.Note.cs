using System.Collections.Generic;
using System.Text;

namespace AuBtechReviewAgent;

// The main.tex of a quiet living review update (decision 0029, step L5): the paper's own header, preamble and front
// page (kind label, title with the version, the version strip and the abstract), then the note's few sections in one
// column, each with any figure it carries, and an appendix with the tables the archive adds. Every word comes from
// LivingNoteText and the other code-written texts; nothing in it is written by the model.
public static partial class PaperLatex
{
    public static string BuildNote(ReviewPaper paper, IReadOnlyList<PaperSection> sections)
    {
        var sb = new StringBuilder();
        Header(sb, paper);
        Preamble(sb, paper);
        sb.AppendLine(@"\begin{document}");
        sb.AppendLine();
        FrontMatter(sb, paper);
        foreach (var section in sections)
        {
            sb.AppendLine($"\\section{{{Heading(section.Heading)}}}\\label{{sec:{Slug(section.Heading)}}}");
            sb.AppendLine();
            sb.AppendLine(Prose(section.Text));
            sb.AppendLine();
            if (!string.IsNullOrWhiteSpace(section.Latex))
            {
                sb.AppendLine(section.Latex);
                sb.AppendLine();
            }
        }
        if (!string.IsNullOrWhiteSpace(paper.AppendixLatex))
        {
            sb.AppendLine(@"\clearpage");
            sb.AppendLine(@"\section*{Appendix}\label{sec:appendix}");
            sb.AppendLine(@"\setcounter{table}{0}");
            sb.AppendLine(@"\renewcommand{\thetable}{A.\arabic{table}}");
            sb.AppendLine(@"\renewcommand{\theHtable}{A.\arabic{table}}");
            sb.AppendLine();
            sb.Append(paper.AppendixLatex);
            sb.AppendLine();
        }
        sb.AppendLine(@"\end{document}");
        return Resolve(sb.ToString(), paper);
    }
}
