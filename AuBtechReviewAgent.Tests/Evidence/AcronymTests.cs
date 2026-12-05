using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #984: an acronym the paper defines keeps its expansion, so HIL is not read as human-in-the-loop.</summary>
public class AcronymTests
{
    private const string Devgan = "We review hardware-in-the-loop (HIL) testing and multi-agent reinforcement learning (MARL) for vehicles. Large Language Models (LLMs) write the test cases.";

    [Fact]
    public void ThePapersOwnDefinitionsAreFound()
    {
        var defined = Acronyms.DefinedIn(Devgan);
        Assert.Equal("hardware-in-the-loop", defined["HIL"]);
        Assert.Equal("multi-agent reinforcement learning", defined["MARL"]);
        Assert.Equal("Large Language Models", defined["LLM"]);
    }

    [Theory]
    [InlineData("results (see Table 2) were stable")]
    [InlineData("the tool (GPT) was used")] // the letters are not in the words before it
    [InlineData("in the USA (US)")] // a long form of one word is not a definition
    public void TextThatIsNotADefinitionIsNotRead(string text) => Assert.Empty(Acronyms.DefinedIn(text));

    [Fact]
    public void TheFirstDefinitionWins()
    {
        var defined = Acronyms.DefinedIn("human-in-the-loop (HIL) review. Later, hardware-in-the-loop (HIL) rigs.");
        Assert.Equal("human-in-the-loop", Assert.Single(defined).Value);
    }

    [Fact]
    public void AFindingGetsTheExpansionAtItsFirstUseOnly()
    {
        var defined = Acronyms.DefinedIn(Devgan);
        var (value, expanded) = Acronyms.Expand("HIL-integrated agentic test pipelines gain coverage, and HIL rigs cost less.", defined);
        Assert.Equal("hardware-in-the-loop (HIL)-integrated agentic test pipelines gain coverage, and HIL rigs cost less.", value);
        Assert.Equal(new[] { "HIL" }, expanded);

        var (plural, _) = Acronyms.Expand("LLMs write tests.", defined);
        Assert.Equal("Large Language Models (LLMs) write tests.", plural);
    }

    [Theory]
    [InlineData("hardware-in-the-loop (HIL) rigs gain coverage.")] // written out already
    [InlineData("Hardware-in-the-loop rigs, or HIL, gain coverage.")] // the long form is there
    [InlineData("Test rigs (HIL) gain coverage.")] // in parentheses: left as the model wrote it
    [InlineData("CAN buses gain coverage.")] // not defined in the paper
    public void AFindingThatNeedsNoExpansionIsLeftAlone(string finding)
    {
        var (value, expanded) = Acronyms.Expand(finding, Acronyms.DefinedIn(Devgan));
        Assert.Equal(finding, value);
        Assert.Empty(expanded);
    }
}
