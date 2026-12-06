using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// With Llm:SecondScreenerModel (#792) the multivocal method, the statement on AI use and the data appendix say that
/// the two screenings are two models, with the systematic review's sentence; without it they say what they said before.
/// </summary>
public class MultivocalSecondScreenerTextTests
{
    private static MultivocalReportInput TwoModels()
    {
        var input = MultivocalScreeningTextTests.Targeted();
        input.Screening.Model = "large-model";
        input.Screening.SecondModel = "other-model";
        return input;
    }

    private static readonly MultivocalPaperFile Paper = new() { Model = "large-model", WrittenUtc = new DateTime(2026, 11, 23) };

    [Fact]
    public void TheMethodNamesBothModelsAndSaysTheKappaIsAgreementBetweenTwoModels()
    {
        string text = MultivocalScreeningText.Method(TwoModels().Screening);

        Assert.Contains("The first screening was made by large-model and the second by other-model, both at temperature 0. ", text);
        Assert.Contains(MethodsSectionWriter.ScreenersSentence("large-model", "other-model"), text);
        Assert.DoesNotContain("the same model", text);
    }

    [Fact]
    public void TheStatementOnAiUseSaysTheSameAndNamesTheSecondModel()
    {
        string text = MultivocalPaper.AiUse(TwoModels(), Paper);

        Assert.Contains("Of these, other-model answered the second screenings, and large-model did every other step that used a model.", text);
        Assert.Contains("Cohen's kappa = 0.90; 2 of 3 targeted second screenings agreed with the first. The first screening was made by large-model and the second by other-model", text);
        Assert.DoesNotContain("same model", text);
    }

    [Fact]
    public void TheDataAppendixNamesTheSecondModel()
    {
        Assert.Equal("Language models: other-model answered the second screenings, and large-model did every other step that used a model",
            MultivocalPaper.ModelsLine(TwoModels(), Paper));
    }

    [Fact]
    public void TheFirstScreeningsOwnModelIsNamedAsTheFirstScreening()
    {
        var input = TwoModels();
        input.Screening.Model = "small-model";

        Assert.Equal("Language models: small-model answered the first screening of every source; other-model answered the second screenings, and large-model did every other step that used a model",
            MultivocalPaper.ModelsLine(input, Paper));
    }

    [Fact]
    public void WithoutASecondModelEveryTextIsAsBefore()
    {
        var input = MultivocalScreeningTextTests.Targeted();

        Assert.Contains("Both screenings are the same model at temperature 0, so κ measures how stable the model's decisions are, not agreement between two people. ", MultivocalScreeningText.Method(input.Screening));
        Assert.Contains("Both screenings were the same model at temperature 0, so kappa measures its stability, not agreement between people. ", MultivocalPaper.AiUse(input, Paper));
        Assert.Equal("Language model: large-model", MultivocalPaper.ModelsLine(input, Paper));
    }
}
