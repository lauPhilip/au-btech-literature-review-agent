using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #944 (run 07eda61c): the rationale, the paper's first text, opened "The protocols integrate cryptographic
/// validation ... [1, 2, 7]" when no protocols had been named. The opening check caught only pronouns ("They", "These");
/// it now also sends back "The" and a plural noun that neither the objective nor the topic names, as a soft check.
/// </summary>
public class RationaleOpeningTests
{
    private const string Objective = "Map how multi-agent systems are kept safe";
    private const string Topic = "safety of multi-agent systems";

    [Theory]
    [InlineData("The protocols integrate cryptographic validation and formal resource preallocation [1, 2].", "The protocols")]
    [InlineData("The proposed mechanisms limit what an agent can do [3].", "The proposed mechanisms")]
    [InlineData("The studies point to gaps in oversight [3].", "The studies")]
    [InlineData("The policies cap tool use [3].", "The policies")]
    public void ADefinitePluralThatNamesNothingYetIsSentBack(string rationale, string opening)
    {
        string? problem = ReviewWriter.RationaleOpeningProblem(rationale, Objective, Topic);
        Assert.StartsWith($"The rationale opens with \"{opening}\", but it is the paper's first text", problem);
        Assert.EndsWith("Open with the subject itself, named in full.", problem);
    }

    [Theory]
    // A normal rationale opens on its subject.
    [InlineData("Multi-agent systems now act with little human oversight [3, 7].")]
    // The noun is the review's own subject, named in the objective or the topic.
    [InlineData("The agents in these systems call tools without review [3].")]
    [InlineData("The systems act with little oversight [3].")]
    // A noun defined in its own sentence names something.
    [InlineData("The risks of autonomous agents grow with their autonomy [3].")]
    [InlineData("The protocols that agents use to delegate tasks are rarely tested [3].")]
    // Not plural, a possessive, or a proper name.
    [InlineData("The rapid adoption of agents raises new risks [3].")]
    [InlineData("The analysis of agent faults is scattered [3].")]
    [InlineData("The Netherlands regulates agent use [3].")]
    [InlineData("The agents’ tools are rarely audited [3].")]
    public void ARationaleThatNamesItsSubjectPasses(string rationale) =>
        Assert.Null(ReviewWriter.RationaleOpeningProblem(rationale, Objective, Topic));

    [Fact]
    public void ThePronounCheckIsAsBefore()
    {
        Assert.StartsWith("The rationale opens with \"They\"", ReviewWriter.RationaleOpeningProblem("They use guards [8].", Objective, Topic));
        Assert.Contains("never with \"The\" and a noun the reader has not met yet, such as \"The protocols\"", ReviewWriter.RationaleRule(WritingProfile.Systematic));
    }

    private const string Unnamed = "The protocols integrate validation layers for delegation [3, 7]. Their safeguards are studied in single workflows [5, 7]. How these safeguards combine across workflows is not yet known.";
    private const string Named = "Multi-agent systems now act with little oversight [3, 7]. Their safeguards are studied in single workflows [5, 7]. How these safeguards combine across workflows is not yet known.";
    private const string Abstract = "This review maps how multi-agent systems are kept safe. Safeguards are studied in single workflows.";

    private static string Front(string rationale) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        { ["title"] = "Agent safety: a systematic review", ["abstract"] = Abstract, ["rationale"] = rationale, ["objectives"] = "To map agent safety." });

    private static readonly SynthesisSection[] Sections = { new() { Field = "synthesis-1", Heading = "Safety", Text = "Agent systems act with little oversight [3, 7]. Safeguards are studied in single workflows [5, 7]." } };

    private static Task<FrontMatter?> Write(FakeChatService model, List<string> notes, string topic = Topic) =>
        ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, topic, Objective, "Studies: 9.", Sections, "", "[3] C. [5] E. [7] G. [9] I.", 9, notes.Add);

    [Fact]
    public async Task TheFrontMatterIsSentBackForARationaleThatOpensOnAnUnnamedPluralAndKeepsTheNextOne()
    {
        var notes = new List<string>();
        var model = new FakeChatService().Returns(Front(Unnamed)).Returns(Front(Named));
        var front = await Write(model, notes);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("never with \"The\" and a noun the reader has not met yet", model.Prompts[0]);
        Assert.Contains("no protocols have been named before it", model.Prompts[1]);
        Assert.Equal(Named, front!.Rationale);
        Assert.Contains(notes, n => n.StartsWith("The front-matter call was sent back for a rationale that opens on something not yet named (1 of 2)"));
    }

    [Fact]
    public async Task ANormalRationaleAndOneOnTheTopicsOwnNounPassInOneCall()
    {
        var notes = new List<string>();
        var model = new FakeChatService().Returns(Front(Named));
        Assert.Equal(Named, (await Write(model, notes))!.Rationale);
        Assert.Single(model.Prompts);

        var onTopic = new FakeChatService().Returns(Front(Unnamed));
        Assert.Equal(Unnamed, (await Write(onTopic, notes, "delegation protocols in multi-agent systems"))!.Rationale);
        Assert.Single(onTopic.Prompts);
        Assert.Empty(notes);
    }
}
