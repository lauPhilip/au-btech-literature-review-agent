using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #987 (run 63e454a5): the rationale stated the review's own findings as background, so a reader met the answer
/// before the method. A rationale sentence that restates a theme sentence is sent back, and the prompt asks for the
/// problem and the gap, with studies cited for context only.
/// </summary>
public class RationaleFindingsTests
{
    private const string Subject = "Map how software frameworks for agentic AI embed safety\nsafety in agentic AI frameworks\nHow do agentic AI frameworks embed safety?";

    private static readonly SynthesisSection[] Themes =
    {
        new() { Field = "synthesis-1", Heading = "Layered safety", Text = "Frameworks embed safety through a layered separation of planning and execution, with a runtime monitor between them [1, 2]. Two frameworks log every tool call [3]." },
    };

    // Run 63e454a5's rationale opened on the theme's finding.
    private const string Run63e454a5 = "Software frameworks for agentic AI embed safety through layered separation of planning and execution [1, 2].";

    private const string Context = "Agentic AI systems now call tools and act on data with little human review, so a single wrong step can cause harm [1]. " +
                                   "How their frameworks build safety into that loop has not been brought together.";

    [Fact]
    public void Run63e454a5sOpeningSentenceRestatesATheme()
    {
        string? problem = ReviewWriter.RationaleFindingProblem(Run63e454a5, Themes, Subject);
        Assert.NotNull(problem);
        Assert.Contains("restates a finding of the results (\"Frameworks embed safety through a layered separation", problem);
        Assert.Contains("cite a study only for the context it gives", problem);
    }

    [Fact]
    public void ContextAndTheGapPass()
    {
        Assert.Null(ReviewWriter.RationaleFindingProblem(Context, Themes, Subject));
        // Words of the subject alone do not make a restatement.
        Assert.Null(ReviewWriter.RationaleFindingProblem("Safety in agentic AI frameworks matters as such frameworks spread [4].", Themes, Subject));
    }

    [Fact]
    public void ThePromptAsksForTheProblemAndTheGap()
    {
        string rule = ReviewWriter.RationaleRule(WritingProfile.Systematic);
        Assert.Contains("the problem, what is known about its setting, what is missing, and why that matters", rule);
        Assert.Contains("never states what the studies found about the research questions or the objective", rule);
        Assert.Contains("Cite a study only for the context it gives", rule);
        Assert.DoesNotContain("using the studies the results cite for it", rule);
    }

    private static string Front(string rationale) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        { ["title"] = "Safety in agentic AI frameworks: a systematic review", ["abstract"] = "The review included three studies.", ["rationale"] = rationale, ["objectives"] = "To map safety." });

    [Fact]
    public async Task TheFrontMatterCallSendsBackARationaleThatRestatesTheResults()
    {
        var model = new FakeChatService().Returns(Front(Run63e454a5)).Returns(Front(Context));
        var front = await ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, "safety in agentic AI frameworks",
            "Map how software frameworks for agentic AI embed safety", "Studies: 3.", Themes, "", "[1] A. [2] B. [3] C. [4] D.", 4);

        Assert.Equal(Context, front!.Rationale);
        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("restates a finding of the results", model.Prompts[1]);
    }
}
