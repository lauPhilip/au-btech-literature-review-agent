using System.Text;

namespace AuBtechReviewAgent;

public static partial class SwimChecklist
{
    /// <summary>
    /// The methods text that names each of SWiM's nine items (Campbell et al., 2020) and says plainly what the synthesis did
    /// for it, written from the run and never by the model. It sits after the synthesis methods, which describe the steps;
    /// this text answers the nine items, and says "no" where the tool does not do the thing.
    /// </summary>
    public static string Methods(SwimFacts f)
    {
        bool themes = f.Themes > 0;
        string studies = f.Included == 1 ? "the included study" : $"the {f.Included} included studies";
        var sb = new StringBuilder("The synthesis is reported to the SWiM guideline for synthesis without meta-analysis (Campbell et al., 2020), item by item. ");
        sb.Append(themes
            ? $"SWiM item 1, grouping studies for synthesis: {studies} {(f.Included == 1 ? "was" : "were")} grouped by {f.Themes} descriptive {(f.Themes == 1 ? "theme" : "themes")} that came from the codes of their findings; the groups were not planned in the protocol, so none was changed after it, and {Uncoded(f)}. "
            : $"SWiM item 1, grouping studies for synthesis: the run coded no themes, so {studies} {(f.Included == 1 ? "was" : "were")} grouped by the themes of an outline step written by the model. ");
        sb.Append("SWiM item 2, the standardised metric: none was used, because no effect size or direction of effect was derived, so each finding stays a statement with its quote. ");
        sb.Append(themes
            ? "SWiM item 3, the synthesis method: thematic synthesis after Thomas and Harden (2008), described under Synthesis Methods, with no vote counting and no statistical test. "
            : "SWiM item 3, the synthesis method: a narrative synthesis, with no vote counting and no statistical test. ");
        sb.Append($"SWiM item 4, the criteria for prioritising results: no result was ranked by its size, direction or risk of bias; in a theme of more than {ReviewWriter.CiteEveryUpTo} studies the text rests on the studies that report its claims most directly, and the studies it does not cite are listed. ");
        sb.Append("SWiM item 5, the investigation of heterogeneity: none was made, since there was no subgroup analysis, meta-regression or other exploration of why results differ. ");
        sb.Append(f.HasCertainty
            ? "SWiM item 6, the certainty of the evidence: it was rated in code for the answer to each research question, as described under Certainty of the Evidence. "
            : "SWiM item 6, the certainty of the evidence: it was not rated, because the run has no answers to research questions to rate. ");
        sb.Append(f.HasEvidenceMap
            ? "SWiM item 7, the data presentation methods: an evidence map shows which studies contribute to which theme, and tables in the appendix list the studies; no plot of effects was drawn, since no effect was derived. "
            : "SWiM item 7, the data presentation methods: tables in the appendix list the studies; there is no evidence map, because the run has no themes to map, and no plot of effects was drawn. ");
        sb.Append("SWiM item 8, where the results are reported: in the section Results & Synthesis, by theme, with a citation for each statement. ");
        sb.Append("SWiM item 9, the limitations of the synthesis: they are named under What This Review Did Not Assess"
            + (f.HasEvidenceLimitations && f.HasReviewLimitations ? ", and in the discussion of the limitations of the evidence and of the review process."
                : f.HasEvidenceLimitations ? ", and in the discussion of the limitations of the evidence."
                : f.HasReviewLimitations ? ", and in the discussion of the limitations of the review process." : ", and nowhere else, because the run wrote no discussion of limitations."));
        return sb.ToString();
    }

    private static string Uncoded(SwimFacts f) =>
        f.Uncoded == 0 ? "every coded study was placed in a theme"
            : $"{f.Uncoded} {(f.Uncoded == 1 ? "study was" : "studies were")} left out of the themes, with the reason listed in the evidence map";
}
