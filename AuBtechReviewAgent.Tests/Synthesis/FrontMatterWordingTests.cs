using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issues #746 and #747 (run 866a897b): an abstract sentence that opens on a numeral, and a rationale sentence that cites a
/// study for what this review read it from, are sent back to the model; the prompt asks for neither. With an abstract
/// frame (issue #1030) the model writes only four parts, all required and held to the words the frame leaves.
/// </summary>
public class FrontMatterWordingTests
{
    private static string Front(string abstractText, string rationale) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        { ["title"] = "Agent memory: a systematic review", ["abstract"] = abstractText, ["rationale"] = rationale, ["objectives"] = "To map agent memory." });

    private static Task<FrontMatter?> WriteAsync(FakeChatService model) => ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, "agent memory", "Map agent memory", "Studies: 2.",
        new[] { new SynthesisSection { Field = "synthesis-1", Heading = "Memory", Text = "Agents keep a running summary [1]." } }, "", "[1] A. [2] B.", 2);

    [Fact]
    public async Task AnAbstractSentenceThatOpensOnANumeralIsSentBack()
    {
        const string rationale = "Agents keep a running summary [1].";
        var model = new FakeChatService()
            .Returns(Front("We read the studies. 2 studies were included.", rationale))
            .Returns(Front("We read the studies. Two of them were included.", rationale));

        var front = await WriteAsync(model);

        Assert.Equal("We read the studies. Two of them were included.", front!.Abstract);
        Assert.Contains("opens on a numeral", model.Prompts[1]);
        Assert.Contains("Never open a sentence with a numeral", model.Prompts[0]);
        Assert.Contains("\"abstract\": one paragraph of 150 to 250 words", model.Prompts[0]);
        Assert.Null(front.ModelAbstract);
    }

    [Fact]
    public async Task ARationaleSentenceThatCitesAStudyForAbstractOnlyReadingIsSentBack()
    {
        const string fragmented = "Agent evaluations appear fragmented across domains and evidence types, with some relying on abstract-only reports and others on full-text analyses [1].";
        const string fixedText = "Agent evaluations appear fragmented across domains and evidence types [1].";
        var model = new FakeChatService()
            .Returns(Front("We read the studies.", fragmented))
            .Returns(Front("We read the studies.", fixedText));

        var front = await WriteAsync(model);

        Assert.Equal(fixedText, front!.Rationale);
        Assert.Contains("cites a source for what this review read it from", model.Prompts[1]);
        Assert.Contains("A sentence that cites a study says only what that study states", model.Prompts[0]);
    }

    private static string Parts(string results, string? limitations = "The evidence is thin.") => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string?>
        { ["title"] = "Agent memory: a systematic review", ["background"] = "Agents forget.", ["results"] = results, ["limitations"] = limitations,
          ["interpretation"] = "Summaries point to a simple fix.", ["rationale"] = "Agents keep a running summary [1].", ["objectives"] = "To map agent memory." });

    [Fact]
    public async Task WithAFrameTheModelWritesFourPartsWithinTheirWordsAndCodeWritesTheRest()
    {
        var frame = new AbstractFrame("The objective set in the protocol was “Map agent memory”.", "The search covered arXiv on 2026-12-06 (UTC).",
            "Of 2 records identified, no duplicates were found and 2 were screened. The review included 2 studies.", "To be completed by the authors.",
            AbstractFrame.RegistrationText(protocol: false));
        string tooLong = string.Join(" ", Enumerable.Repeat("Agents keep a running summary.", 60));
        var model = new FakeChatService().Returns(Parts("Agents keep a running summary.", limitations: null)).Returns(Parts(tooLong)).Returns(Parts("Agents keep a running summary."));

        var front = await ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, "agent memory", "Map agent memory", "Studies: 2.",
            new[] { new SynthesisSection { Field = "synthesis-1", Heading = "Memory", Text = "Agents keep a running summary [1]." } }, "", "[1] A. [2] B.", 2, frame: frame);

        Assert.Contains("\"background\":\"...\",\"results\":\"...\",\"limitations\":\"...\",\"interpretation\":\"...\"", model.Prompts[0]);
        Assert.Contains("Results (opening): Of 2 records identified", model.Prompts[0]);
        Assert.Contains("\"background\", \"results\", \"limitations\" and \"interpretation\" must all be given", model.Prompts[1]);
        Assert.Contains($"leave {frame.ModelWordBudget}", model.Prompts[2]);
        Assert.Equal("Background: Agents forget.\n\nResults: Agents keep a running summary.\n\nLimitations: The evidence is thin.\n\nInterpretation: Summaries point to a simple fix.", front!.ModelAbstract);
        Assert.Equal(frame.Assemble(front.ModelAbstract), front.Abstract);
        Assert.StartsWith("Background: Agents forget.\n\nObjectives: The objective set in the protocol was", front.Abstract);
        Assert.EndsWith("Registration: The review was not registered, and no protocol was recorded.", front.Abstract);
    }
}
