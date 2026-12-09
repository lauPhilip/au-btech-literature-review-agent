using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The rapid brief's evidence table (decision 0021, docs/roadmap/rapid-review.md: "one row per included study: design,
// setting, main finding, MMAT"), written in code from the verified extraction, never by the model. Each row gives the
// study's reference number, its type, its sample or setting, its first reported key finding and how many MMAT criteria
// it met. A value whose supporting quote was not found in the study's text carries a dagger, as in the systematic
// review's Table A.2, and the note under the table explains it only when a row has one. A failed extraction says so in
// its row. The table follows the shared style (design/README.md): caption above, three rules, no vertical lines. The
// reference numbers are one braced \cite of "refN", which PaperLatex resolves to the bibliography's keys.
public static class RapidEvidenceTable
{
    public const string Caption = "Evidence table: the included studies";
    public const string Label = "tab:evidence";
    public const string DaggerNote = "The supporting quote given by the model was not found in the study's text; treat the value with caution.";

    public static string Latex(IReadOnlyList<StudyExtraction> extractions, Func<string, string> escape)
    {
        if (extractions.Count == 0) return "";
        bool dagger = false;
        string Value(EvidencedValue? v)
        {
            if (v == null || string.IsNullOrWhiteSpace(v.Value) || v.Value.Trim().Equals(StudyExtractor.NotReported, StringComparison.OrdinalIgnoreCase)) return StudyExtractor.NotReported;
            if (!v.QuoteVerified) dagger = true;
            return escape(v.Value.Trim()) + (v.QuoteVerified ? "" : "$^{\\dagger}$");
        }
        var sb = new StringBuilder();
        sb.AppendLine(@"{\small");
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{>{\hsize=0.3\hsize}Y >{\hsize=0.8\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=2.3\hsize}Y >{\hsize=0.6\hsize}Y}");
        sb.Append(PaperLatex.TableHead(escape(Caption), Label, @"\textbf{Ref.} & \textbf{Study type} & \textbf{Sample or setting} & \textbf{Main finding} & \textbf{MMAT met}"));
        foreach (var e in extractions.OrderBy(e => e.ReferenceNumber))
        {
            string cite = @"{\cite{ref" + e.ReferenceNumber + "}}";
            if (e.Error != null)
            {
                sb.AppendLine($"{cite} & \\multicolumn{{4}}{{l}}{{Extraction failed.}} \\\\ \\addlinespace");
                continue;
            }
            string type = escape(string.IsNullOrWhiteSpace(e.StudyType) ? StudyExtractor.NotReported : e.StudyType.Trim());
            string finding = Value(e.KeyFindings.FirstOrDefault(f => !string.IsNullOrWhiteSpace(f.Value) && !f.Value.Trim().Equals(StudyExtractor.NotReported, StringComparison.OrdinalIgnoreCase)));
            string met = e.Appraisal.Count == 0 ? "not appraised" : $"{e.AppraisalYes} of {e.Appraisal.Count}";
            sb.AppendLine($"{cite} & {type} & {Value(e.Sample)} & {finding} & {met} \\\\ \\addlinespace");
        }
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}}");
        if (dagger) sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize $^{\dagger}$ " + escape(DaggerNote) + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }
}
