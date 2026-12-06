using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The multivocal protocol with Llm:SecondScreenerModel (#792): it names both models, and is unchanged without one.</summary>
public class MultivocalSecondScreenerProtocolTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrprot-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private const string OneModel = "Both screenings are the same model at temperature 0, so kappa measures how stable its decisions are, not agreement between two people. ";

    [Fact]
    public void TheProtocolNamesBothModelsAndSaysTheKappaIsAgreementBetweenTwoModels()
    {
        string text = MultivocalProtocol.Write(MultivocalPlan.Example(), Guid.NewGuid(), DateTime.UtcNow, screeningModel: "small-model", secondScreenerModel: "other-model");

        Assert.Contains("The first screening is made by small-model and the second by other-model, both at temperature 0. ", text);
        Assert.Contains(MethodsSectionWriter.ScreenersSentence("small-model", "other-model"), text);
        Assert.DoesNotContain(OneModel, text);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("small-model", "")]
    [InlineData("small-model", "small-model")]
    public void WithoutAnotherSecondModelTheProtocolIsAsBefore(string first, string second)
    {
        var plan = MultivocalPlan.Example();
        var (runId, now) = (Guid.NewGuid(), DateTime.UtcNow);

        Assert.Equal(MultivocalProtocol.Write(plan, runId, now), MultivocalProtocol.Write(plan, runId, now, screeningModel: first, secondScreenerModel: second));
        Assert.Contains(OneModel, MultivocalProtocol.Write(plan, runId, now));
    }

    [Fact]
    public async Task ThePlannerWritesTheProtocolWithTheModelsItWasGiven()
    {
        var store = new RunStore(_root);
        var planner = new MultivocalPlanner(store) { ScreeningModel = "small-model", SecondScreenerModel = "other-model" };
        var (runId, _) = await planner.CreateAsync(MultivocalPlan.Example("grey"));

        Assert.Contains("the second by other-model", File.ReadAllText(Path.Join(store.FolderOf(runId), RunStore.ProtocolFile)));
    }
}
