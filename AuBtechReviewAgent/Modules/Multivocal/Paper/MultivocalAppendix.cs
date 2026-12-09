using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The data appendix of a multivocal paper (issue #1445, decision 0028): the tables the shared report style puts after
// the references in every report, as the systematic report's Tables A.1 to A.3. Table A.1 lists the sources the results
// rest on, by the reference number their findings carry; Table A.2 gives each theme's quotations, chosen as the data
// appendix chooses them (MultivocalReporter.Representative), each a finding whose quote was found in the kept page
// text; Table A.3 says how each guideline G1-G14 was followed, with the same rows as the data appendix except G14,
// which speaks of the paper. Everything is written in code from the run's files; the only model text is the themes'
// names, and the note under Table A.2 says so. The paper page draws these tables and main.tex writes them in its
// appendix, before the statements on the use of AI, so the two cannot differ.
public static class MultivocalAppendix
{
    public const string SourcesCaption = "Sources the results rest on";
    public const string QuotationsCaption = "Quotations behind each theme";
    public const string GuidelinesCaption = "How the guidelines were followed (G1–G14)";

    private static readonly double[] SourceWidths = { 0.6, 3.2, 1.8, 0.8, 1.6, 1.0 };
    private static readonly double[] QuotationWidths = { 1.5, 3.8, 0.5 };
    private static readonly double[] GuidelineWidths = { 0.6, 1.6, 3.6 };

    public static IReadOnlyList<PaperTable> Tables(MultivocalReportInput input)
    {
        var numbers = MultivocalReporter.SourceNumbers(input.Extraction);
        var tables = new List<PaperTable> { Sources(input, numbers) };
        if (Quotations(input, numbers) is { Rows.Count: > 0 } quotations) tables.Add(quotations);
        tables.Add(Guidelines(input));
        return tables;
    }

    public static string Latex(MultivocalReportInput input)
    {
        var sb = new StringBuilder();
        foreach (var table in Tables(input))
        {
            var widths = table.Caption switch
            {
                SourcesCaption => SourceWidths,
                QuotationsCaption => QuotationWidths,
                _ => GuidelineWidths,
            };
            sb.Append(MultivocalPaperParts.WideTable(table, "tab:appendix-" + PaperLatex.Slug(table.Caption), widths));
            sb.AppendLine(@"\bigskip");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static PaperTable Sources(MultivocalReportInput input, IReadOnlyDictionary<string, int> numbers)
    {
        var rows = MultivocalReporter.RepositoryRows(input, numbers)
            .Select(r => (IReadOnlyList<string>)new[] { $"[{r.Number}]", r.Title, r.Kind, r.Tier, r.Quality, r.Accessed })
            .ToList();
        string quality = input.Ledger.HasFormalPool
            ? "Quality is a grey source's score on the guidelines' checklist (G11), or an academic source's MMAT appraisal."
            : "Quality is the source's score on the guidelines' checklist (G11).";
        return new PaperTable(SourcesCaption, new[] { "Ref.", "Title", "Kind", "Outlet tier", "Quality", "Accessed" }, rows,
            $"The number is the source's reference number, and its findings' ids carry it (finding F3.2 comes from source 3). {quality} Accessed is the day the page's text was kept; the address and the archived copy are in the reference.");
    }

    private static PaperTable Quotations(MultivocalReportInput input, IReadOnlyDictionary<string, int> numbers)
    {
        var byId = input.Synthesis.Findings.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());
        var rows = new List<IReadOnlyList<string>>();
        foreach (var theme in MultivocalPaperParts.ShownThemes(input))
        {
            var findings = theme.Findings.Where(byId.ContainsKey).Select(id => byId[id]);
            bool first = true;
            foreach (var f in MultivocalReporter.Representative(findings))
            {
                string reference = numbers.TryGetValue(f.Address, out int n) ? $"[{n}]" : "";
                rows.Add(new[] { first ? $"{theme.Question}: {theme.Name}" : "", $"\"{f.Quote.Trim()}\" ({f.Attribute}: {f.Value})", reference });
                first = false;
            }
        }
        return new PaperTable(QuotationsCaption, new[] { "Theme", "Quotation (attribute: value)", "Ref." }, rows,
            $"Up to {MultivocalReporter.QuotesPerTheme} quotations a theme, each from another source, from the highest outlet tier and quality first. Each is a finding whose quote was found word for word in the kept text of its source. The themes' names were written by the language model; everything else was chosen in code.");
    }

    private static PaperTable Guidelines(MultivocalReportInput input)
    {
        var rows = MultivocalReporter.GuidelineRows(input).Select(r => (IReadOnlyList<string>)(r[0] == "G14"
            ? new[] { r[0], r[1], "This paper and its data appendix, written from the run's files: the method, the counts, the tables and the references in code; the discussion gives the implications for practitioners and researchers and the benefits of the review." }
            : r)).ToList();
        return new PaperTable(GuidelinesCaption, MultivocalReporter.GuidelineHeaders, rows);
    }
}
