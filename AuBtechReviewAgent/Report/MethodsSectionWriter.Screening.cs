using System;

namespace AuBtechReviewAgent;

// The sentences on who did the two screenings (#777): one model with two prompts, as before, or a second model for the
// second screening (Llm:SecondScreenerModel). They say how each record was screened twice, what the agreement of the
// two screenings measures, and who screened, for the limitations (PRISMA item 23c). Written from the models the stages
// went to, never by the model; each sentence ends with a space. A disagreement between the two screenings is settled by
// a third reading against the criteria (#1138), and the sentence says how many records it included and excluded and how
// many it could not settle and kept. A run from before the third reading, with none settled, is still said to have
// resolved its disagreements by inclusion.
public static partial class MethodsSectionWriter
{
    public static bool TwoScreeningModels(string model, string? secondModel) =>
        !string.IsNullOrWhiteSpace(secondModel) && !secondModel.Trim().Equals((model ?? "").Trim(), StringComparison.Ordinal);

    public static string DualScreeningSentence(string model, string? secondModel) => TwoScreeningModels(model, secondModel)
        ? $"Each remaining record was screened twice, first by a language model {ModelInBrackets(model, "temperature 0")} and then by a second, different language model {ModelInBrackets(secondModel!, "temperature 0")}, with two independent prompts that work through the criteria in a different order, using its title, authors, date, venue and abstract as returned by the source. "
        : $"Each remaining record was screened twice by a language model {ModelInBrackets(model, "temperature 0")} with two independent prompts that work through the criteria in a different order. Each screening used the record's title, authors, date, venue and abstract as returned by the source. ";

    public static string ScreenersSentence(string model, string? secondModel) => TwoScreeningModels(model, secondModel)
        ? "The two screenings come from two different models as well as two prompts, so their agreement depends less on the blind spots of one model, but it is still agreement between two language models, not inter-rater reliability between independent human reviewers. "
        : Agreement.SameModelSentence("screenings");

    public static string ScreenedBy(string model, string? secondModel, bool screenedTwice) => !screenedTwice
        ? $"the language model {model}"
        : TwoScreeningModels(model, secondModel)
            ? $"the language models {model} and {secondModel!.Trim()}, once each with independent prompts"
            : $"the language model {model}, twice with independent prompts";

    public static string DisagreementSentence(ReviewStats stats)
    {
        int n = stats.ScreeningDisagreements;
        string these = $"the {n} disagreement{(n == 1 ? " was" : "s were")}";
        if (stats.DisagreementsSettled == 0)
            return $"{these} resolved by inclusion and flagged for human attention. ";
        int kept = n - stats.DisagreementsSettled, excluded = stats.DisagreementsExcluded, included = stats.DisagreementsSettled - excluded;
        string text = $"{these} settled by a third reading, a separate model call that saw the record, the eligibility criteria and the reasoning of both screenings and had to quote the criterion that decided {(n == 1 ? "it" : "each")}; ";
        text += $"it included {included} and excluded {excluded} of the {stats.DisagreementsSettled} record{(stats.DisagreementsSettled == 1 ? "" : "s")} it settled";
        if (kept > 0) text += $", and the {kept} that it could not settle {(kept == 1 ? "was" : "were")} kept";
        return text + $"; {(n == 1 ? "it was" : "each was")} flagged for human attention, and the settlement and its reason are in the run ledger. ";
    }
}
