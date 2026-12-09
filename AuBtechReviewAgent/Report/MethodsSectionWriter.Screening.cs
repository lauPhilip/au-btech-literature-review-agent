using System;

namespace AuBtechReviewAgent;

// The sentences on who did the two screenings (#777): one model with two prompts, as before, or a second model for the
// second screening (Llm:SecondScreenerModel). They say how each record was screened twice, what the agreement of the
// two screenings measures, and who screened, for the limitations (PRISMA item 23c). Written from the models the stages
// went to, never by the model; each sentence ends with a space. A disagreement of the two is settled by a third reading
// (#1138); a run from before it, with no third readings on file, keeps the sentence that it was resolved by inclusion.
// The temperature is the one the run's calls were sent (#1371): "temperature 0", or the model's default when the model
// takes none, as Claude does.
public static partial class MethodsSectionWriter
{
    public const string ZeroTemperature = "temperature 0";

    public const string DefaultTemperature = "the model's default temperature";

    public static bool TwoScreeningModels(string model, string? secondModel) =>
        !string.IsNullOrWhiteSpace(secondModel) && !secondModel.Trim().Equals((model ?? "").Trim(), StringComparison.Ordinal);

    public static string DualScreeningSentence(string model, string? secondModel, string temperature = ZeroTemperature) => TwoScreeningModels(model, secondModel)
        ? $"Each remaining record was screened twice, first by a language model {ModelInBrackets(model, temperature)} and then by a second, different language model {ModelInBrackets(secondModel!, temperature)}, with two independent prompts that work through the criteria in a different order, using its title, authors, date, venue and abstract as returned by the source. "
        : $"Each remaining record was screened twice by a language model {ModelInBrackets(model, temperature)} with two independent prompts that work through the criteria in a different order. Each screening used the record's title, authors, date, venue and abstract as returned by the source. ";

    public static string ScreenersSentence(string model, string? secondModel) => TwoScreeningModels(model, secondModel)
        ? "The two screenings come from two different models as well as two prompts, so their agreement depends less on the blind spots of one model, but it is still agreement between two language models, not inter-rater reliability between independent human reviewers. "
        : Agreement.SameModelSentence("screenings");

    public static string ScreenedBy(string model, string? secondModel, bool screenedTwice) => !screenedTwice
        ? $"the language model {model}"
        : TwoScreeningModels(model, secondModel)
            ? $"the language models {model} and {secondModel!.Trim()}, once each with independent prompts"
            : $"the language model {model}, twice with independent prompts";

    public static string DisagreementSentence(ReviewStats stats, string thirdModel, string temperature = ZeroTemperature)
    {
        int disagreements = stats.ScreeningDisagreements, read = Math.Min(stats.ThirdReadings, disagreements);
        int excluded = Math.Min(stats.ThirdReadingExclusions, read), failed = disagreements - read;
        string were = disagreements == 1 ? " was" : "s were";
        if (disagreements == 0) return "there were no disagreements to resolve. ";
        if (read == 0) return $"the {disagreements} disagreement{were} resolved by inclusion and flagged for human attention. ";
        string kept = failed == 0 ? "" : $" The third reading could not be made for {failed}, which {(failed == 1 ? "was" : "were")} kept.";
        return $"the {disagreements} disagreement{were} settled by a third reading, in which a language model {ModelInBrackets(thirdModel, temperature)} " +
            $"saw the record, the criteria and both screenings' decisions and reasons and decided again: {read - excluded} included and {excluded} excluded.{kept} " +
            "Every disagreement was flagged for human attention. ";
    }
}
