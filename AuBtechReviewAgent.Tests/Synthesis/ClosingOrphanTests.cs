using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #947, the closing call: a reading-basis sentence is dropped before the checks (#802) and never sent back, so a
/// limitations paragraph left opening on "These designs" was printed as it was in run 07eda61c. The call is now sent back
/// once for it; an answer that still has it is kept, and the notes say so. Issue #1179: limitations that only retell
/// results, as in the Kozak rerun 460d00ba, are sent back once, and opened with a sentence written in code when they
/// still name no limitation.
/// </summary>
public class ClosingOrphanTests
{
    private const string Read = "Seven records were read in full text, and three only from their abstracts.";
    private const string These = "These designs leave real-world deployment outcomes unmeasured.";
    private const string Named = "Simulation designs leave real-world deployment outcomes unmeasured.";

    private const string Retold = "A simulation-based cost analysis found equal or lower annual costs [1].";

    private static ReviewEvidence Evidence(bool designs = false) => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}.",
            CannotShowCause = designs ? r < 3 : null, Weak = designs && r == 3 ? "not empirical" : null }).ToList(),
        BaseFacts = "3 studies.",
    };

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Recovery", Text = "Supervisors restart failed agent steps [1, 2]." },
    };

    private static string Closing(string limitations) => System.Text.Json.JsonSerializer.Serialize(new
    {
        limitations,
        implications = "Teams should add supervisors.",
        futureResearchPoints = new[] { new { point = "Certification needs its own trials.", population = "certification", outcome = "trials" } },
        conclusion = "Safe agent loops need recovery first, and certification is still open.",
    });

    private static Task<ClosingSections?> Write(FakeChatService model, List<string> notes, bool designs = false) =>
        ReviewWriter.WriteClosingAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", "Included: 3.", Sections,
            "Recovery and oversight work together [1, 2].", Evidence(designs), 3, notes.Add, Array.Empty<string>(), null, null);

    [Theory]
    [InlineData(true, "Of the 3 studies behind the findings, 2 have designs that cannot show cause, such as cross-sectional, qualitative or case-study designs, and 1 is weak evidence on its own, being not empirical or meeting few appraisal criteria. " + Retold)]
    [InlineData(false, Retold)]
    public async Task LimitationsThatOnlyRetellResultsAreSentBackOnceThenOpenedInCode(bool designs, string expected)
    {
        var model = new FakeChatService().RespondsWith(_ => Closing($"{Read} {Retold}"));
        var notes = new List<string>();

        var closing = await Write(model, notes, designs);

        Assert.Single(model.Prompts, p => p.Contains("the limitations of the evidence retell results and name no limitation"));
        Assert.Equal(expected, closing!.EvidenceLimitations);
        Assert.Contains(notes, n => n.StartsWith(designs ? "The limitations of the evidence named no limitation, so code opened them" : "The limitations of the evidence were kept although they still name no limitation"));
        Assert.Null(ReviewWriter.LimitationlessProblem(Named, WritingProfile.Systematic));
        Assert.Null(ReviewWriter.CodeLimitation(Evidence(), WritingProfile.Systematic));
    }

    [Fact]
    public async Task ALimitationsParagraphLeftPointingBackIsSentBackOnceAndTheRepairIsKept()
    {
        var model = new FakeChatService().Returns(Closing($"{Read} {These}")).Returns(Closing(Named));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("then points back to nothing", model.Prompts[1]);
        Assert.Equal(Named, closing!.EvidenceLimitations);
        Assert.Contains(notes, n => n.StartsWith("The closing call was sent back for a sentence left pointing back to one dropped in code (1 of 2)"));
    }

    [Fact]
    public async Task OneStillLeftAfterTheSendBackIsKeptWithANote()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing($"{Read} {These}"));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Equal(These, closing!.EvidenceLimitations);
        Assert.Single(model.Prompts, p => p.Contains("then points back to nothing"));
        Assert.Contains(notes, n => n.StartsWith("In the limitations, the sentence after the dropped one now opens on \"These\""));
    }

    [Fact]
    public async Task ADropThatLeavesANamedSubjectIsNotSentBack()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing($"{Read} {Named}"));

        var closing = await Write(model, new List<string>());

        Assert.Single(model.Prompts);
        Assert.Equal(Named, closing!.EvidenceLimitations);
    }
}
