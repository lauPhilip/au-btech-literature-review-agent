using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #987 (run 63e454a5): the abstract states measured figures as found, without "may", and says how certain the
/// answer is once instead of hedging every finding.
/// </summary>
public class AbstractHedgeTests
{
    private static readonly AnswerCertainty[] Low = { new("RQ1", "low"), new("RQ2", "low") };

    // Run 63e454a5's abstract, with the background and method sentences around its findings.
    private const string Run63e454a5 =
        "Agentic AI systems act on their own, which raises safety questions. This systematic review searched three databases and included five studies. " +
        "The findings suggest that frameworks may embed safety in layered separation of planning and execution. " +
        "Frameworks may also use runtime monitors that stop unsafe actions. " +
        "Strong evaluators may achieve only moderate performance on safety classification, and unsafe behavior rates may range widely across models. " +
        "These mechanisms may be evaluated with benchmarks of agent behaviour.";

    private const string AsFound =
        "Agentic AI systems act on their own, which raises safety questions. This systematic review searched three databases and included five studies. " +
        "Frameworks embedded safety in layered separation of planning and execution, and used runtime monitors that stop unsafe actions. " +
        "One study reported 76.7% F1 for strong evaluators on safety classification, and another found unsafe behaviour in 49.06% to 72.72% of tasks across models. " +
        "Together, the findings suggest that layered designs may make agents safer. The evidence for these answers is of low certainty.";

    [Fact]
    public void Run63e454a5sAbstractHedgesEveryFindingAndIsSentBack()
    {
        string? problem = ReviewWriter.AbstractHedgeProblem(Run63e454a5);
        Assert.NotNull(problem);
        Assert.Contains("4 sentences hedge with \"may\", \"might\" or \"could\"", problem);
        Assert.Contains("say how certain the evidence is once, about the answer", problem);
    }

    [Fact]
    public void AMeasuredFigureHedgedWithMayIsSentBack()
    {
        Assert.Contains("hedges a measured figure with \"may\"",
            ReviewWriter.AbstractHedgeProblem("Strong evaluators may achieve only 76.7 % F1 on safety classification."));
        Assert.Contains("hedges a measured figure with \"might\"",
            ReviewWriter.AbstractHedgeProblem("Unsafe behaviour rates might range from 49.06 % to 72.72 % across models."));
        Assert.Contains("hedges a measured figure with \"could\"",
            ReviewWriter.AbstractHedgeProblem("Risk-source diagnosis could reach an accuracy of 0.336."));
    }

    [Fact]
    public void FindingsStatedAsFoundWithOneHedgedReadingPass()
    {
        Assert.Null(ReviewWriter.AbstractHedgeProblem(AsFound));
        // "could not" states a fact, a count is not a measured figure, and two hedged sentences are allowed.
        Assert.Null(ReviewWriter.AbstractHedgeProblem("The full text could not be retrieved for 3 studies. Agents may retry. Monitors might help. Logs help."));
    }

    [Fact]
    public void ThePromptAsksForFiguresAsFoundAndTheCertaintyOnce()
    {
        string rated = ReviewWriter.AbstractHedgeRule(Low);
        Assert.Contains("state it as the study reported it (\"one study reported 76.7% F1\"), never with \"may\", \"might\" or \"could\"", rated);
        Assert.Contains("Say how certain the evidence is once, in one sentence about the answer to the question", rated);
        Assert.DoesNotContain("states every general claim", rated);
        string unrated = ReviewWriter.AbstractHedgeRule(null);
        Assert.Contains("never with \"may\", \"might\" or \"could\"", unrated);
        Assert.DoesNotContain("Say how certain", unrated);
    }

    private static string Front(string abstractText) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        { ["title"] = "Agent safety: a systematic review", ["abstract"] = abstractText, ["rationale"] = "Agents act on their own [1].", ["objectives"] = "To map agent safety." });

    [Fact]
    public async Task TheFrontMatterCallSendsBackAHedgedAbstract()
    {
        var model = new FakeChatService().Returns(Front(Run63e454a5)).Returns(Front(AsFound));
        var front = await ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, "agent safety", "Map agent safety",
            "Studies: 5. Databases: 3. F1 76.7%; unsafe 49.06% to 72.72%.",
            new[] { new SynthesisSection { Field = "synthesis-1", Heading = "Safety", Text = "Frameworks embed safety [1]." } }, "", "[1] A. [2] B.", 2, certainty: Low);

        Assert.Equal(AsFound, front!.Abstract);
        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("Say how certain the evidence is once", model.Prompts[0]);
        Assert.Contains("4 sentences hedge with \"may\"", model.Prompts[1]);
    }
}
