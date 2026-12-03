using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #947: in run 07eda61c the limitations' first sentence only said what the review read, so it was dropped in code
/// (#802), and the next sentence, "These designs leave ... unmeasured.", became the opening with nothing before it to name
/// any designs. A drop that leaves the next sentence pointing back to it is now on file, and the closing call is sent back
/// for it once.
/// </summary>
public class DroppedSentenceOpeningTests
{
    private const string Dropped = "Seven records were read in full text, and three only from their abstracts.";
    private const string These = "These designs leave real-world deployment outcomes unmeasured.";

    [Theory]
    [InlineData("These designs leave outcomes unmeasured.", "These")]
    [InlineData("Such protocols are untested.", "Such")]
    [InlineData("They rely on simulation.", "They")]
    [InlineData("This gap matters for deployment.", "This")]
    [InlineData("The evidence rests on small trials [1].", null)]
    [InlineData("This review found no field trials.", null)]
    [InlineData("This systematic review covers seven studies.", null)]
    [InlineData("Thesis work is excluded.", null)]
    public void APointerOpeningIsFoundAndTheReviewNamingItselfIsNot(string sentence, string? word) =>
        Assert.Equal(word, ReviewWriter.PointerOpening(sentence));

    [Fact]
    public void AReadingBasisDropThatLeavesAPointerIsNotedAndReported()
    {
        var notes = new List<string>();
        var orphans = new List<(string Dropped, string Next)>();

        string kept = ReviewWriter.DropReadingBasis($"{Dropped} {These} Field trials are missing.", "the limitations", notes, orphans);

        Assert.Equal($"{These} Field trials are missing.", kept);
        Assert.Equal((Dropped, These), Assert.Single(orphans));
        Assert.Equal(2, notes.Count);
        Assert.Equal($"In the limitations, the sentence after the dropped one now opens on \"These\", which pointed back to it, so it may read as pointing to nothing: \"{These}\"", notes[1]);
    }

    [Fact]
    public void ADropAtTheEndOfAParagraphOrBeforeANamedSubjectLeavesNoOrphan()
    {
        var notes = new List<string>();
        var orphans = new List<(string Dropped, string Next)>();

        ReviewWriter.DropReadingBasis($"The evidence rests on small trials [1]. {Dropped}\n\n{These}", "the limitations", notes, orphans);
        ReviewWriter.DropReadingBasis($"{Dropped} The designs were mostly simulations.", "the limitations", notes, orphans);

        Assert.Empty(orphans);
        Assert.Equal(2, notes.Count);
    }

    [Fact]
    public void AnUncitedFindingDropThatLeavesAPointerIsNoted()
    {
        var notes = new List<string>();

        string kept = ReviewWriter.DropUncitedAttribution("Studies found that 42 agents failed. Such failures came from tool misuse [1].", "3 studies.", "the discussion", notes);

        Assert.Equal("Such failures came from tool misuse [1].", kept);
        Assert.Contains(notes, n => n.StartsWith("In the discussion, the sentence after the dropped one now opens on \"Such\""));
    }

    [Fact]
    public void ARepeatedAnswerDropThatLeavesAPointerIsNoted()
    {
        const string answer = "Agent loops recover through supervisors that restart failed steps [1, 2].";
        var notes = new List<string>();

        string kept = ReviewWriter.DropRepeatedAnswers("Agent loops recover through supervisors that restart failed steps. This makes recovery the first design goal.", new[] { answer }, notes);

        Assert.Equal("This makes recovery the first design goal.", kept);
        Assert.Contains(notes, n => n.StartsWith("In the conclusion, the sentence after the dropped one now opens on \"This\""));
    }
}
