using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issues #746 and #747 (run 866a897b): an abstract sentence that opens on a numeral, and a rationale sentence that cites a
/// study for what this review read it from, are sent back to the model; the prompt asks for neither. With an abstract
/// frame (issue #1030) the model writes only four parts, all required and held to the words the frame leaves, and findings
/// that give the frame's record counts again are sent back once, then kept with a note (issue #1115).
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
            "Of 9 records identified, 2 duplicates were removed, and 7 were screened. The review included 2 studies.", "To be completed by the authors.",
            AbstractFrame.RegistrationText(protocol: false), Identified: 9, Screened: 7);
        string tooLong = string.Join(" ", Enumerable.Repeat("Agents keep a running summary.", 60));
        const string repeating = "Of 9 records identified, 7 were screened. Agents keep a running summary.";
        var model = new FakeChatService().Returns(Parts("Agents keep a running summary.", limitations: null)).Returns(Parts(tooLong))
            .Returns(Parts(repeating)).Returns(Parts("Agents keep a running summary."));
        var notes = new List<string>();

        var front = await WriteFramedAsync(model, frame, notes);

        Assert.Equal(4, model.Prompts.Count);
        Assert.Contains("\"background\":\"...\",\"results\":\"...\",\"limitations\":\"...\",\"interpretation\":\"...\"", model.Prompts[0]);
        Assert.Contains("Results (opening): Of 9 records identified", model.Prompts[0]);
        Assert.Contains("the counts already give the records identified, removed and screened, the studies included and the themes, so do not state them again and start with what the studies found", model.Prompts[0]);
        Assert.Contains("\"background\", \"results\", \"limitations\" and \"interpretation\" must all be given", model.Prompts[1]);
        Assert.Contains($"leave {frame.ModelWordBudget}", model.Prompts[2]);
        Assert.Contains("the findings give the 9 records identified and the 7 records screened again", model.Prompts[3]);
        Assert.Contains(notes, n => n.StartsWith("The front-matter call was sent back for findings that repeat the counts written in code (2 of 2)"));
        Assert.Equal("Background: Agents forget.\n\nResults: Agents keep a running summary.\n\nLimitations: The evidence is thin.\n\nInterpretation: Summaries point to a simple fix.", front!.ModelAbstract);
        Assert.Equal(frame.Assemble(front.ModelAbstract), front.Abstract);
        Assert.StartsWith("Background: Agents forget.\n\nObjectives: The objective set in the protocol was", front.Abstract);
        Assert.EndsWith("Registration: The review was not registered, and no protocol was recorded.", front.Abstract);

        var stubborn = new FakeChatService().Returns(Parts(repeating)).Returns(Parts(repeating));
        var kept = new List<string>();
        Assert.Contains("Results: Of 9 records identified, 7 were screened.", (await WriteFramedAsync(stubborn, frame, kept))!.ModelAbstract);
        Assert.Equal(2, stubborn.Prompts.Count);
        Assert.Contains(kept, n => n.StartsWith("The abstract was kept although its findings still repeat the counts written in code: the findings give the 9 records identified"));
    }

    private static Task<FrontMatter?> WriteFramedAsync(FakeChatService model, AbstractFrame frame, List<string> notes) =>
        ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, "agent memory", "Map agent memory", "Records identified: 9; records screened: 7. Studies: 2.",
            new[] { new SynthesisSection { Field = "synthesis-1", Heading = "Memory", Text = "Agents keep a running summary [1]." } }, "", "[1] A. [2] B.", 2, notes.Add, frame: frame);
}
