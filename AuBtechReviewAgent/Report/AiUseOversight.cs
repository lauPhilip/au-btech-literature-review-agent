using System.Globalization;
using System.Text;

namespace AuBtechReviewAgent;

// What a person did or did not check, how each step was validated and what its known limits are, for the statement on
// AI use (RAISE 8c and 8e, Flemyng et al. 2025). Written in code from the run's ledger. A run nobody watched says so:
// the human check of screening decisions is optional and an API run never has it. The sentence on screening and the
// citation counts are the statement's own, so they are not repeated here.
public static class AiUseOversight
{
    public static bool HumanChecked(ReviewState state) => state.HumanScreeningReviewRequested && state.Stats.HumanReviewed > 0;

    public static string Humans(ReviewState state)
    {
        var sb = new StringBuilder();
        sb.Append(HumanChecked(state)
            ? "The human check of screening decisions is optional, and it was used for this run. "
            : "The human check of screening decisions is optional, and it was not used for this run, so nobody confirmed a screening decision inside the tool. ");
        sb.Append("The tool records no check by a person of the extracted values, the quality appraisal, the themes or the written text; only the checks in code described here were made. ");
        return sb.ToString();
    }

    public static string Validation(ReviewState state)
    {
        var inv = CultureInfo.InvariantCulture;
        var s = state.Stats;
        var sb = new StringBuilder();
        sb.Append(s.ScreeningKappa is double k && s.DualScreened > 0
            ? string.Create(inv, $"Screening was validated by agreement between the two prompts (Cohen's kappa = {k:0.00} over {s.DualScreened} records), which shows how stable the decisions are and not how right they are. ")
            : "Screening has no agreement figure, because the run did not screen every record twice. ");
        sb.Append("Extraction and appraisal were validated by the quote rule: a value or answer counts only when its quote is found word for word in the paper's text, and the table marks a value whose quote was not found. ");
        if (s.CodingKappa is double c)
            sb.Append(string.Create(inv, $"The themes were coded twice by prompts of the same model (kappa = {c:0.00}), which measures robustness to the prompt and not agreement between people. "));
        return sb.ToString();
    }

    public static string Limits() =>
        "The known limits are these. A model can misread a paper, and the quote rule catches a quote that is not in the text but not a true quote read the wrong way. " +
        "The screening uses titles and abstracts only. The tool was not compared with a review made by people in this run, so its errors are not measured against a human standard. " +
        "A model can also repeat the bias of its training data, for example towards papers in English or on well-known topics, and nothing in the run measures that bias. ";
}
