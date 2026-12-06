using System;

namespace AuBtechReviewAgent;

/// <summary>
/// The sentences on who did the two screenings (#777): one model with two prompts, as before, or a second model for the
/// second screening (Llm:SecondScreenerModel). Written from the models the stages went to, never by the model.
/// </summary>
public static partial class MethodsSectionWriter
{
    /// <summary>Whether the second screening went to another model than the first.</summary>
    public static bool TwoScreeningModels(string model, string? secondModel) =>
        !string.IsNullOrWhiteSpace(secondModel) && !secondModel.Trim().Equals((model ?? "").Trim(), StringComparison.Ordinal);

    /// <summary>The sentence on how each record was screened twice, ending with a space.</summary>
    public static string DualScreeningSentence(string model, string? secondModel) => TwoScreeningModels(model, secondModel)
        ? $"Each remaining record was screened twice, first by a language model {ModelInBrackets(model, "temperature 0")} and then by a second, different language model {ModelInBrackets(secondModel!, "temperature 0")}, with two independent prompts that work through the criteria in a different order, using its title, authors, date, venue and abstract as returned by the source. "
        : $"Each remaining record was screened twice by a language model {ModelInBrackets(model, "temperature 0")} with two independent prompts that work through the criteria in a different order. Each screening used the record's title, authors, date, venue and abstract as returned by the source. ";

    /// <summary>What the agreement of the two screenings measures, ending with a space.</summary>
    public static string ScreenersSentence(string model, string? secondModel) => TwoScreeningModels(model, secondModel)
        ? "The two screenings come from two different models as well as two prompts, so their agreement depends less on the blind spots of one model, but it is still agreement between two language models, not inter-rater reliability between independent human reviewers. "
        : Agreement.SameModelSentence("screenings");

    /// <summary>Who screened, for the limitations (PRISMA item 23c): "the language model X, twice with independent prompts".</summary>
    public static string ScreenedBy(string model, string? secondModel, bool screenedTwice) => !screenedTwice
        ? $"the language model {model}"
        : TwoScreeningModels(model, secondModel)
            ? $"the language models {model} and {secondModel!.Trim()}, once each with independent prompts"
            : $"the language model {model}, twice with independent prompts";
}
