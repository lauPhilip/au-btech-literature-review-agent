using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

public static partial class Amstar2Checklist
{
    /// <summary>
    /// The critical weaknesses, named plainly for the limitations of the review. Built from the rows of the table, so the
    /// limitations never say more or less than the table does. Empty when the table has no weakness to name.
    /// </summary>
    public static string CriticalWeaknesses(IReadOnlyList<AmstarRow> rows)
    {
        AmstarRow R(string item) => rows.Single(r => r.Item == item);
        var parts = new List<string>();
        if (R("5").Status == AmstarStatus.No) parts.Add("No second person screened the records.");
        else if (R("5").Status == AmstarStatus.PartialYes) parts.Add("A second person checked only some of the screening decisions.");
        if (R("2").Status != AmstarStatus.Yes)
            parts.Add(R("2").Status == AmstarStatus.No ? "No protocol was recorded." : "The protocol was written before the search but not registered or published.");
        if (R("4").Status != AmstarStatus.Yes)
            parts.Add("The search used bibliographic databases only, with no study registry, no grey literature and no expert, which a systematic run does not search.");
        if (R("6").Status == AmstarStatus.No || R("9").Status == AmstarStatus.PartialYes)
            parts.Add("One model extracted the data and appraised the studies, once, with no second person.");
        if (R("11").Status == AmstarStatus.NotApplicable)
            parts.Add("No meta-analysis was done, and the risk of bias due to missing results was not assessed.");
        if (parts.Count == 0) return "";
        return "Read against AMSTAR 2 (Shea et al., 2017), the review has critical weaknesses, which the table in the appendix gives item by item. " + string.Join(" ", parts);
    }

    /// <summary>The critical weaknesses of a finished run, for the limitations of the review; the rows are the table's own.</summary>
    public static string Weaknesses(ReviewState state) =>
        CriticalWeaknesses(Rows(AmstarFacts.From(state, state.Stats.Included, !string.IsNullOrWhiteSpace(state.ProtocolSha256), false, false, null, null, null)));

    /// <summary>
    /// The four ROBIS domains (Whiting et al., 2016), one sentence each, as this run stands. The tool does not rate its own
    /// concern: a rating is for a reader to give.
    /// </summary>
    public static IReadOnlyList<(string Domain, string Sentence)> RobisDomains(AmstarFacts f)
    {
        string checkedBy = f.HumanReviewed > 0
            ? $"a person checked {f.HumanReviewed} of the decisions and the model made the rest"
            : "a model made every decision and no person checked one inside the tool";
        return new List<(string, string)>
        {
            ("1. Study eligibility criteria",
                (f.HasProtocol ? "The criteria were fixed in the protocol before the search" : "The criteria are stated in the paper")
                + ", but the reviewer set them as free text without the PICO parts, and the paper does not justify the study designs it chose."),
            ("2. Identification and selection of studies",
                $"The search covered {f.Databases} database{(f.Databases == 1 ? "" : "s")}{(f.ChainingDone ? " and the citations of the included studies" : "")}, with no registry, grey literature or expert, and {checkedBy}, so studies may have been missed or wrongly left out."),
            ("3. Data collection and study appraisal",
                "One model extracted the data and applied MMAT 2018 once, each value backed by a quote checked in code, but no second person extracted or appraised, and the funding of the included studies was not recorded."),
            ("4. Synthesis and findings",
                "The findings were synthesised in words as themes, " + (f.HasCertainty ? "with a certainty rating that counts studies failing their appraisal," : "without a certainty rating,")
                + " but no meta-analysis was done and neither heterogeneity nor the risk of bias due to missing results was assessed."),
        };
    }

    /// <summary>The AMSTAR 2 table in LaTeX with the label <paramref name="label"/>, all text escaped, then the four ROBIS domains and the references.</summary>
    public static string Latex(IReadOnlyList<AmstarRow> rows, AmstarFacts facts, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l >{\hsize=0.9\hsize}Y >{\hsize=1.0\hsize}Y >{\hsize=1.1\hsize}Y}");
        sb.Append(PaperLatex.TableHead("Self-appraisal against AMSTAR 2", label, @"\textbf{Item} & \textbf{What AMSTAR 2 asks} & \textbf{Where reported} & \textbf{Status}"));
        foreach (var row in rows)
        {
            string item = row.Item + (row.Critical ? "*" : "");
            sb.AppendLine($"{escape(item)} & {escape(row.Question)} & {(row.Where.Length == 0 ? "--" : PrismaChecklist.Link(escape(row.Where)))} & {escape(StatusText(row))}\\\\ \\addlinespace");
        }
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        sb.AppendLine(@"\vspace{6pt}\noindent\textbf{The four ROBIS domains.} " + escape("Each domain of ROBIS (Whiting et al., 2016) is answered in one sentence as this run stands; the tool does not rate its own concern."));
        foreach (var (domain, sentence) in RobisDomains(facts))
            sb.AppendLine($"\\par\\smallskip\\noindent\\textit{{{escape(domain)}.}} {escape(sentence)}");
        sb.AppendLine(@"\par");
        string note = "An asterisk marks a critical domain of AMSTAR 2. The table is written in code from the run's ledger, and a status is Yes only when the ledger shows the thing was done as AMSTAR 2 asks. "
            + "The tool gives no overall confidence rating: AMSTAR 2's authors advise against a score, and the tool does not judge its own review. Items follow " + Amstar + ", and the domains follow " + Robis + ".";
        sb.AppendLine(@"\vspace{4pt}\noindent{\scriptsize " + escape(note) + @"\par}");
        return sb.ToString();
    }
}
