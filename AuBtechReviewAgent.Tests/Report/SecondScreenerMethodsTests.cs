using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The methods text with Llm:SecondScreenerModel (#777): both screening models are named, and the agreement is not
/// called that of one model. Without the setting, the text is word for word what it was.
/// </summary>
public class SecondScreenerMethodsTests
{
    private static readonly ReviewStats Dual = new() { Screened = 10, Included = 4, Excluded = 6, DualScreened = 10, ScreeningDisagreements = 1, ScreeningKappa = 0.78 };

    [Fact]
    public void ASecondModelIsNamedForTheSecondScreening()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "open-mistral-nemo" };

        string text = MethodsSectionWriter.SelectionProcess(false, Dual, modelName: options.DisplayNameFor("screening"),
            secondModelName: options.DisplayNameFor(LlmOptions.SecondScreeningStage));

        Assert.Contains("screened twice, first by a language model (mistral-small-latest, Mistral API, temperature 0) and then by a second, different language model (open-mistral-nemo, Mistral API, temperature 0), with two independent prompts", text);
        Assert.Contains("agreement between two language models, not inter-rater reliability", text);
        Assert.DoesNotContain("two prompts of the same model", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("mistral-small-latest")]
    public void WithoutASecondModelTheTextIsAsBefore(string second)
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = second };
        string before = MethodsSectionWriter.SelectionProcess(false, Dual, modelName: options.DisplayNameFor("screening"));

        string text = MethodsSectionWriter.SelectionProcess(false, Dual, modelName: options.DisplayNameFor("screening"),
            secondModelName: options.DisplayNameFor(LlmOptions.SecondScreeningStage));

        Assert.Equal(before, text);
        Assert.Contains("screened twice by a language model (mistral-small-latest, Mistral API, temperature 0) with two independent prompts", text);
        Assert.Contains(Agreement.SameModelSentence("screenings"), text);
    }

    [Fact]
    public void ARunScreenedOnceNamesOneModelWhateverTheSetting()
    {
        var once = new ReviewStats { Screened = 10, Included = 4, Excluded = 6 };

        string text = MethodsSectionWriter.SelectionProcess(false, once, modelName: "mistral-small-latest (Mistral API)", secondModelName: "open-mistral-nemo (Mistral API)");

        Assert.Contains("screened once by a language model (mistral-small-latest, Mistral API, temperature 0)", text);
        Assert.DoesNotContain("open-mistral-nemo", text);
    }

    [Fact]
    public void TheLimitationsNameBothModels()
    {
        var state = new ReviewState { DualScreeningRequested = true, Stats = new ReviewStats { DualScreened = 20, Included = 2, FullTextRetrieved = 2 } };

        string two = MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "m", "open-mistral-nemo (Mistral API)");
        Assert.Contains("screened by the language models mistral-small-latest (Mistral API) and open-mistral-nemo (Mistral API), once each with independent prompts, and no human reviewer", two);

        string one = MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "m", "mistral-small-latest (Mistral API)");
        Assert.Equal(MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "m"), one);

        var single = new ReviewState { Stats = new ReviewStats { Included = 2, FullTextRetrieved = 2 } };
        Assert.DoesNotContain("open-mistral-nemo", MethodsSectionWriter.ReviewProcessLimitations(single, "m", "m", "open-mistral-nemo (Mistral API)"));
    }
}
