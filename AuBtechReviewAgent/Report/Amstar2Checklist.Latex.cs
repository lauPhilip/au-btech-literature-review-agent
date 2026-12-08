using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The AMSTAR 2 table in LaTeX, all text escaped, followed by the four ROBIS domains (Whiting et al., 2016), one
// sentence each as the run stands, and the references. The tool does not rate its own concern in ROBIS: a rating is for
// a reader to give. The weaknesses are named plainly for the limitations of the review, built from the table's own
// rows, so the limitations never say more or less than the table does. Only a critical item rated No is a critical
// weakness (AMSTAR 2 marks 2, 4, 7, 9, 11, 13 and 15 critical; a not-applicable item is none), and items the limitations
// already state (screening and extraction by one model, without a person) are not said twice (#1156).
public static partial class Amstar2Checklist
{
    public static string CriticalWeaknesses(IReadOnlyList<AmstarRow> rows)
    {
        AmstarRow R(string item) => rows.Single(r => r.Item == item);
        var critical = rows.Where(r => r.Critical && r.Status == AmstarStatus.No)
            .Select(r => $"Item {r.Item} ({r.Question.ToLowerInvariant()}): {r.Reason}.").ToList();
        var partial = new List<string>();
        if (R("2").Status == AmstarStatus.PartialYes) partial.Add("The protocol was written before the search but not registered or published.");
        if (R("4").Status == AmstarStatus.PartialYes)
            partial.Add("The search used bibliographic databases only, with no study registry, no grey literature and no expert, which a systematic run does not search.");
        if (R("11").Status == AmstarStatus.NotApplicable)
            partial.Add("No meta-analysis was done, and the risk of bias due to missing results was not assessed.");
        const string lead = "Read against AMSTAR 2 (Shea et al., 2017), ";
        const string table = "as the table in the appendix gives item by item.";
        if (critical.Count == 0)
            return partial.Count == 0 ? "" : lead + "no critical item of the review fails, but some are met only in part or do not apply, " + table + " " + string.Join(" ", partial);
        string count = critical.Count == 1 ? "a critical weakness" : $"{critical.Count} critical weaknesses";
        return lead + $"the review has {count}, " + table + " " + string.Join(" ", critical)
            + (partial.Count == 0 ? "" : " Other items are met only in part or do not apply. " + string.Join(" ", partial));
    }

    public static string Weaknesses(ReviewState state, bool hasCertainty = false)
    {
        var names = PrismaReviewEngine.NamesFor(state);
        return CriticalWeaknesses(Rows(AmstarFacts.From(state, state.Stats.Included, !string.IsNullOrWhiteSpace(state.ProtocolSha256), hasCertainty, false,
            names.Search, names.Extraction, names.Appraisal)));
    }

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
        sb.AppendLine(@"\vspace{6pt}\noindent\textbf{The four ROBIS domains.} " + escape(RobisIntro));
        foreach (var (domain, sentence) in RobisDomains(facts))
            sb.AppendLine($"\\par\\smallskip\\noindent\\textit{{{escape(domain)}.}} {escape(sentence)}");
        sb.AppendLine(@"\par");
        sb.AppendLine(@"\vspace{4pt}\noindent{\scriptsize " + escape(Note) + @"\par}");
        return sb.ToString();
    }
}
