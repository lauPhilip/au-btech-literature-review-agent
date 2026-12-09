using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The figures of section 3 of the systematic review's main.tex, drawn in code from the included papers and the run's
// counters: the flow diagram, papers per year, platforms and venues. The platform pie has one slice per source that
// contributed papers, including sources added later; a single slice is drawn as a full circle, since a 0-360 degree arc
// renders as a line. The year axis is built from the included papers themselves (it used to be fixed at 2023-2026, so
// papers from other years or with no year disappeared), plotted at x = 1..n with the years as tick labels because
// pgfplots symbolic coordinates cannot hold "n.d.". The \small that came with the tables of the studies stays with
// them, so the rest of the paper keeps its text size. Records found by citation chaining are their own slice of the
// platform pie, not the database whose id they carry; IEEE and ACM Transactions are journals; and a pie's legend leaves
// out a group with no studies (#1163).
public partial class PrismaReviewEngine
{
    private static string DataFiguresLatex(List<IncludedPaperMetricRow> records, ReviewState? state)
    {
        int journalCount = records.Count(r => r.VenueType.Equals("Journals", StringComparison.OrdinalIgnoreCase) || r.VenueType.Equals("Transactions", StringComparison.OrdinalIgnoreCase));
        int conferenceCount = records.Count(r => r.VenueType.Equals("Conferences", StringComparison.OrdinalIgnoreCase));
        int proceedingsCount = records.Count(r => r.VenueType.Equals("Proceedings", StringComparison.OrdinalIgnoreCase));
        int preprintCount = records.Count(r => r.VenueType.Equals("Preprints", StringComparison.OrdinalIgnoreCase) || r.VenueType.Equals("Other", StringComparison.OrdinalIgnoreCase));
        int bookCount = records.Count(r => r.VenueType.Equals(ApaCitationBuilder.BookChapters, StringComparison.OrdinalIgnoreCase));

        var platformSlices = records
            .GroupBy(SourceLabel)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select((g, i) => (Label: g.Key, Count: g.Count(), Color: PieColors[i % PieColors.Length]))
            .ToList();

        var publicationsByYear = records
            .GroupBy(r => r.Year > 0 ? r.Year.ToString() : "nodate")
            .OrderBy(g => g.Key == "nodate" ? "9999" : g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count());
        if (publicationsByYear.Count == 0) publicationsByYear[DateTime.UtcNow.Year.ToString()] = 0;
        var yearKeys = publicationsByYear.Keys.ToList();
        string yearTicks = string.Join(",", Enumerable.Range(1, yearKeys.Count));
        string yearLabels = string.Join(",", yearKeys.Select(k => k == "nodate" ? "n.d." : k));
        string yearPoints = string.Join(" ", yearKeys.Select((k, i) => string.Create(CultureInfo.InvariantCulture, $"({i + 1},{publicationsByYear[k]})")));
        int yearAxisMax = Math.Max(4, publicationsByYear.Values.DefaultIfEmpty(0).Max() + 1);

        var sb = new StringBuilder();
        sb.AppendLine((state != null ? @"Figure~\ref{fig:flow} shows the flow of records through the review, and " : "")
            + @"Figure~\ref{fig:years} shows the included papers by year, Figure~\ref{fig:platforms} by the source that returned them and Figure~\ref{fig:venues} by venue.");
        sb.AppendLine();
        if (state != null)
        {
            var flow = PrismaFlowCounts.From(state);
            sb.AppendLine(@"\begin{figure}[H]");
            sb.AppendLine(@"\centering");
            sb.AppendLine(PrismaFlowDiagram.ToTikz(flow));
            sb.AppendLine(@"\caption{PRISMA 2020 flow diagram of this " + (state.LivingUpdate == null ? "run" : "update") + (flow.IsConsistent ? "" : " (note: the run's counters do not fully add up; see transparent-process.json)") + @"}\label{fig:flow}");
            sb.AppendLine(@"\end{figure}");
            sb.AppendLine(@"\vspace{6pt}");
        }

        sb.AppendLine(@"\begin{figure}[H]");
        sb.AppendLine(@"\centering");

        sb.AppendLine(@"\begin{minipage}{0.32\textwidth}");
        sb.AppendLine(@"\centering");
        sb.AppendLine(@"\begin{tikzpicture}[scale=0.65]");
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"\\begin{{axis}}[ybar, xtick={{{yearTicks}}}, xticklabels={{{yearLabels}}}, xmin=0.5, xmax={yearKeys.Count + 0.5}, ymin=0, ymax={yearAxisMax}, ylabel={{Papers}}, xlabel={{Year}}, nodes near coords, width=\\textwidth, height=5.5cm, bar width=10pt]"));
        sb.AppendLine($"\\addplot[fill=navyLight] coordinates {{{yearPoints}}};");
        sb.AppendLine(@"\end{axis}");
        sb.AppendLine(@"\end{tikzpicture}");
        sb.AppendLine($@"\caption{{{ReportHeadings.Years}}}\label{{fig:years}}");
        sb.AppendLine(@"\end{minipage}\hfill");

        sb.AppendLine(@"\begin{minipage}{0.32\textwidth}");
        sb.AppendLine(@"\centering");
        sb.AppendLine(@"\begin{tikzpicture}[scale=0.55]");
        sb.Append(LatexPie(platformSlices));
        sb.AppendLine(@"\end{tikzpicture}");
        sb.AppendLine($@"\caption{{{ReportHeadings.Platforms}}}\label{{fig:platforms}}");
        sb.AppendLine(@"\end{minipage}\hfill");

        sb.AppendLine(@"\begin{minipage}{0.32\textwidth}");
        sb.AppendLine(@"\centering");
        sb.AppendLine(@"\begin{tikzpicture}[scale=0.55]");
        sb.Append(LatexPie(new List<(string, int, string)>
        {
            ("Journals", journalCount, "navy!55"), ("Conferences", conferenceCount, "navyLight"),
            ("Proceedings", proceedingsCount, "navyPale"),
            ("Preprints", preprintCount, "gray!40"),
        }.Concat(bookCount > 0 ? new[] { ("Book chapters", bookCount, "gray!15") } : Array.Empty<(string, int, string)>()).ToList()));
        sb.AppendLine(@"\end{tikzpicture}");
        sb.AppendLine($@"\caption{{{ReportHeadings.Venues}}}\label{{fig:venues}}");
        sb.AppendLine(@"\end{minipage}");
        sb.AppendLine(@"\end{figure}");
        sb.AppendLine(@"\vspace{10pt}");
        sb.AppendLine(@"\small");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    private static readonly string[] PieColors = { "navy!55", "navyLight", "navyPale", "gray!40", "navy!30", "gray!15", "navy!15", "gray!60" };

    public static string LatexPie(IReadOnlyList<(string Label, int Count, string Color)> slices)
    {
        var sb = new StringBuilder();
        double total = slices.Sum(x => x.Count);
        if (total <= 0)
        {
            sb.AppendLine(@"\draw[fill=gray!20] (0,0) circle (1.2cm); \node at (0,0) {No Data};");
            return sb.ToString();
        }
        double start = 0;
        foreach (var (label, count, color) in slices.Where(x => x.Count > 0))
        {
            double d = count / total * 360;
            if (d >= 359.999)
                sb.AppendLine($"\\draw[fill={color}] (0,0) circle (1.2cm); \\node at (0,0) {{\\scriptsize {count}}};");
            else
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"\\draw[fill={color}] (0,0) -- ({start:0.###}:1.2cm) arc ({start:0.###}:{start + d:0.###}:1.2cm) -- cycle; \\node at ({start + d / 2:0.###}:0.8cm) {{\\scriptsize {count}}};"));
            start += d;
        }
        sb.AppendLine(@"\matrix [draw,below,matrix of nodes,font=\tiny,at={(current bounding box.south)},yshift=-0.4cm] {");
        var cells = slices.Where(x => x.Count > 0).Select(x => $"\\node[fill={x.Color},label=right:({x.Count}) {PaperLatex.Escape(x.Label)}] {{}};").ToList();
        for (int i = 0; i < cells.Count; i += 2)
            sb.AppendLine(i + 1 < cells.Count ? $"{cells[i]} & {cells[i + 1]} \\\\" : $"{cells[i]} & \\\\");
        sb.AppendLine(@"};");
        return sb.ToString();
    }

}
