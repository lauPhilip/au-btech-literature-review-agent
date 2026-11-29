using AuBtechReviewAgent;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Llm:SecondScreenerModel (#777): an optional model for the second screening only, so the two screeners of a
/// systematic review need not share one model's blind spots. Empty, it changes nothing.
/// </summary>
public class SecondScreenerModelTests
{
    private static readonly string[] OtherStages = { "screening", "peer-review-filter", "citation-check", "extraction", "outline", "unlabelled" };

    [Theory]
    [InlineData("")]
    [InlineData("mistral-small-latest")]
    public void WithoutTheSettingBothScreeningsUseOneModel(string fastModel)
    {
        var options = new LlmOptions { FastModel = fastModel };

        Assert.False(options.HasSecondScreenerModel);
        Assert.Equal(options.ModelFor("screening"), options.ModelFor(LlmOptions.SecondScreeningStage));
    }

    [Theory]
    [InlineData("", "mistral-large-latest")]
    [InlineData("mistral-small-latest", " mistral-small-latest ")]
    public void TheModelOfTheFirstScreeningIsNotASecondModel(string fastModel, string second)
    {
        var options = new LlmOptions { FastModel = fastModel, SecondScreenerModel = second };

        Assert.False(options.HasSecondScreenerModel);
        Assert.Equal(options.ModelFor("screening"), options.ModelFor(LlmOptions.SecondScreeningStage));
    }

    [Theory]
    [InlineData("", "open-mistral-nemo")]
    [InlineData("mistral-small-latest", "open-mistral-nemo")]
    [InlineData("mistral-small-latest", "mistral-large-latest")]
    public void ASecondModelTakesTheSecondScreeningAndNothingElse(string fastModel, string second)
    {
        var before = new LlmOptions { FastModel = fastModel };
        var options = new LlmOptions { FastModel = fastModel, SecondScreenerModel = " " + second };

        Assert.True(options.HasSecondScreenerModel);
        Assert.Equal(second, options.ModelFor(LlmOptions.SecondScreeningStage));
        foreach (var stage in OtherStages) Assert.Equal(before.ModelFor(stage), options.ModelFor(stage));
    }

    [Fact]
    public void TheSecondScreenersClientHasItsOwnModelAndEffort()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "open-mistral-nemo", FastParallelism = 12 };

        var client = options.ForSecondScreener();
        Assert.Equal("open-mistral-nemo", client.Model);
        Assert.Equal("none", client.ReasoningEffort);
        Assert.Equal(12, client.QualityParallelism);

        options.SecondScreenerReasoningEffort = "low";
        Assert.Equal("low", options.ForSecondScreener().ReasoningEffort);
    }

    [Fact]
    public void TheCopyWithoutTheSecondScreenerKeepsEveryOtherSetting()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "open-mistral-nemo", QualityParallelism = 5, ReasoningEffort = "medium" };

        var copy = options.WithoutSecondScreener();
        Assert.False(copy.HasSecondScreenerModel);
        Assert.Equal("mistral-small-latest", copy.ModelFor(LlmOptions.SecondScreeningStage));
        Assert.Equal((5, "medium", "mistral-small-latest"), (copy.QualityParallelism, copy.ReasoningEffort, copy.FastModel));
        Assert.Equal("open-mistral-nemo", options.SecondScreenerModel); // the original is unchanged
    }

    [Fact]
    public async Task TheRouterSendsTheSecondScreeningToItsOwnClient()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "open-mistral-nemo" };
        var (main, fast, second) = (Fake(), Fake(), Fake());
        var router = new StageRoutedChatService(main, options, ("mistral-small-latest", fast), ("open-mistral-nemo", second));

        await Call(router, "screening");
        await Call(router, LlmOptions.SecondScreeningStage);
        await Call(router, "outline");

        Assert.Equal(new[] { "outline" }, main.Prompts);
        Assert.Equal(new[] { "screening" }, fast.Prompts);
        Assert.Equal(new[] { LlmOptions.SecondScreeningStage }, second.Prompts);
        Assert.Equal("open-mistral-nemo", router.ModelFor(LlmOptions.SecondScreeningStage));
    }

    [Fact]
    public async Task TheMainModelAsSecondScreenerUsesTheMainClient()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "mistral-large-latest" };
        var (main, fast) = (Fake(), Fake());
        var router = new StageRoutedChatService(main, fast, options);

        await Call(router, LlmOptions.SecondScreeningStage);
        await Call(router, "screening");

        Assert.Equal(new[] { LlmOptions.SecondScreeningStage }, main.Prompts);
        Assert.Equal(new[] { "screening" }, fast.Prompts);
    }

    private static FakeChatService Fake() => new FakeChatService().RespondsWith(_ => "{}");

    private static async Task Call(IChatCompletionService chat, string stage)
    {
        using (LlmStage.Begin(stage))
            await chat.GetChatMessageContentsAsync(new ChatHistory(stage));
    }
}
