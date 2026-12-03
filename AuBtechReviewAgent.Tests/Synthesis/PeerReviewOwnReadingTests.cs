using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #957: in run 07eda61c the theme call wrote two sentences of the review's own reading without a citation, the
/// peer review asked for citations on them, and its revision added "[1,2,7]" and "[4]". The critique is now told such a
/// sentence is correct without a citation, and a revision that adds one is sent back once and then rejected.
/// </summary>
public class PeerReviewOwnReadingTests
{
    private const string Together = "Together these indicate that safety is enforced both at the agent-architecture level and at the protocol level, though the evidence does not explain whether one layer suffices without the other";
    private const string Gap = "The remaining gap is that no framework pairs local-first deployment with enterprise-grade security";
    private const string Findings = "Agent architectures enforce safety through sandboxed tools [1, 2]. Protocols sign every message between agents [7]. A local-first assistant keeps all data on the device [4].";
    private static readonly string Before = $"{Findings} {Together}. {Gap}.";

    [Fact]
    public void ACitationAddedToTheRunsTwoOwnReadingSentencesIsAProblem()
    {
        Assert.Contains("which the text before gave without a citation", ReviewWriter.OwnReadingCitationAddedProblem(Before, $"{Findings} {Together} [1,2,7]. {Gap}.", "the revision"));
        Assert.Contains(Gap, ReviewWriter.OwnReadingCitationAddedProblem(Before, $"{Findings} {Together}. {Gap} [4].", "the revision"));
        Assert.Null(ReviewWriter.OwnReadingCitationAddedProblem(Before, Before, "the revision"));
    }

    [Fact]
    public void ASentenceAlreadyCitedBeforeIsNotHeldAgainstTheRevision()
    {
        string cited = $"{Findings} {Gap} [4].";
        Assert.Null(ReviewWriter.OwnReadingCitationAddedProblem(cited, cited, "the revision"));
        Assert.Null(ReviewWriter.OwnReadingCitationAddedProblem(cited, $"{Findings} {Gap}, as one study notes [4].", "the revision"));
    }

    [Fact]
    public void ACitationAddedToAStudysFindingPasses()
    {
        Assert.Null(ReviewWriter.OwnReadingCitationAddedProblem("Protocols sign every message between agents.", "Protocols sign every message between agents [7].", "the revision"));
        Assert.Null(ReviewWriter.OwnReadingCitationAddedProblem(Before, $"{Findings} Signed messages also carry a timestamp [7]. {Together}. {Gap}.", "the revision"));
    }

    [Fact]
    public void ANewOwnReadingSentenceIsHeldToTheWritingStepsRule()
    {
        Assert.NotNull(ReviewWriter.OwnReadingCitationAddedProblem(Findings, $"{Findings} The remaining gap is evaluation at scale [4].", "the revision"));
        Assert.Null(ReviewWriter.OwnReadingCitationAddedProblem(Findings, $"{Findings} The remaining gap is evaluation at scale.", "the revision"));
    }

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 7).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Layered safety", Sources = new[] { 1, 2, 4, 7 } } },
        BaseFacts = "7 studies.",
    };

    private static List<SynthesisSection> Sections() => new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Layered safety", Text = Before },
    };

    private const string Critique = """{"comments":[{"section":"synthesis-1","severity":"medium","issue":"Synthesis claims such as 'Together these indicate...' lack inline citations.","suggestion":"Add citations to the supporting studies (e.g., [1,2,7])."}]}""";

    private static string Revision(string text) => $$"""{"text":"{{text}}"}""";

    [Fact]
    public async Task TheCritiqueIsToldTheOwnReadingTakesNoCitationAndTheRevisionThatAddsOneIsSentBack()
    {
        string fixedText = $"{Findings} Both layers rely on signed or sandboxed calls [1, 7]. {Together}. {Gap}.";
        var model = new FakeChatService().Returns(Critique)
            .Returns(Revision($"{Findings} {Together} [1,2,7]. {Gap} [4]."))
            .Returns(Revision(fixedText));
        var sections = Sections();
        var notes = new List<string>();

        var (log, _) = await ReviewWriter.PeerReviewAsync(model, WritingProfile.Systematic, sections, "", Evidence(), 7, 1, notes.Add);

        Assert.Contains(ReviewWriter.CritiqueOwnReadingRule(WritingProfile.Systematic), model.Prompts[0]);
        Assert.Contains(ReviewWriter.OwnReadingRule(WritingProfile.Systematic), model.Prompts[1]);
        Assert.Contains("YOUR PREVIOUS ANSWER WAS REJECTED: the revision: \"" + Together + " [1,2,7].\"", model.Prompts[2]);
        Assert.True(Assert.Single(log.SectionRevisions).Applied);
        Assert.Equal(fixedText, sections[0].Text);
        Assert.Contains($"{Together}. {Gap}.", sections[0].Text);
        Assert.Contains(notes, n => n.StartsWith("The peer-review revision was sent back for a citation added to the review's own reading"));
    }

    [Fact]
    public async Task ARevisionThatStillAddsTheCitationIsRejectedAndTheUncitedSentencesSurvive()
    {
        string cited = Revision($"{Findings} {Together} [1,2,7]. {Gap} [4].");
        var model = new FakeChatService().Returns(Critique).Returns(cited).Returns(cited);
        var sections = Sections();

        var (log, _) = await ReviewWriter.PeerReviewAsync(model, WritingProfile.Systematic, sections, "", Evidence(), 7, 1);

        var revision = Assert.Single(log.SectionRevisions);
        Assert.False(revision.Applied);
        Assert.StartsWith("Revision rejected: the revision: \"" + Together + " [1,2,7].\"", revision.Note);
        Assert.Equal(Before, sections[0].Text);
        Assert.Equal(log.SynthesisBefore, log.SynthesisAfter);
    }

    [Fact]
    public async Task AnOrdinaryRevisionThatCitesAFindingIsApplied()
    {
        string revised = $"{Findings} Signed messages also carry a timestamp [7]. {Together}. {Gap}.";
        var model = new FakeChatService()
            .Returns("""{"comments":[{"section":"synthesis-1","severity":"medium","issue":"Thin on protocols.","suggestion":"Say what the signatures carry."}]}""")
            .Returns(Revision(revised));
        var sections = Sections();

        var (log, _) = await ReviewWriter.PeerReviewAsync(model, WritingProfile.Systematic, sections, "", Evidence(), 7, 1);

        Assert.True(Assert.Single(log.SectionRevisions).Applied);
        Assert.Equal(revised, sections[0].Text);
    }

    [Fact]
    public async Task TheDiscussionsRevisionMayNotCiteItsOwnReadingEither()
    {
        string discussion = $"Sandboxing and signing complement each other [1, 7]. {Gap}.";
        string cited = Revision($"Sandboxing and signing complement each other [1, 7]. {Gap} [4].");
        var model = new FakeChatService()
            .Returns("""{"comments":[{"section":"discussion","severity":"high","issue":"The gap lacks a citation.","suggestion":"Cite [4]."}]}""")
            .Returns(cited).Returns(cited);

        var (log, after) = await ReviewWriter.PeerReviewAsync(model, WritingProfile.Systematic, Sections(), discussion, Evidence(), 7, 1);

        Assert.False(Assert.Single(log.SectionRevisions).Applied);
        Assert.Equal(discussion, after);
    }
}
