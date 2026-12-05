using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #986: the self-check's "Diagram links" note says when the concept map was shown as a list.</summary>
public class SelfCheckMapListTests
{
    private static ReviewArtifact Listed() => new()
    {
        Kind = ArtifactKinds.ConceptMap,
        Nodes = new() { new() { Id = "n1", Label = "Supervisor checks [1]" }, new() { Id = "n2", Label = "Audit logs [3]" } },
        ShownAsList = "only 0 of its 2 boxes kept a link, and a map whose boxes mostly stand alone shows no relations",
    };

    [Fact]
    public void AMapShownAsAListIsANoteOnTheCitationCheck()
    {
        var input = new PaperCheckInput { MapShownAsList = ArtifactMap.MethodsSentence(Listed()).Trim(), Included = new() { 1 } };

        var check = SelfCheckPaper.Check(input, "citation-check");

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        var e = Assert.Single(check.Evidence);
        Assert.Equal(("Diagram links", "Shown as a list of its concepts"), (e.Part, e.Text));
        Assert.StartsWith("The concept map is shown as a list of its 2 concepts, because only 0 of its 2 boxes kept a link", e.Detail);
    }

    [Fact]
    public void BothNotesStandTogetherWhenTheLinksWereMostlyReadingToo()
    {
        var input = new PaperCheckInput { MapLinks = new PaperMapLinks(4, 3, 0), MapShownAsList = "The concept map is shown as a list.", Included = new() { 1 } };

        var check = SelfCheckPaper.Check(input, "citation-check");

        Assert.Equal(new[] { "3 of 4 links are the review's own reading", "Shown as a list of its concepts" }, check.Evidence.Select(e => e.Text));
    }

    [Fact]
    public void TheSystematicInputTakesTheNoteFromTheReportsArtifact()
    {
        var audit = new SystematicSelfCheck.Audit(null, null, 0, Array.Empty<UncodedStudy>());

        var listed = SystematicSelfCheck.Input(new PrismaReport { Artifact = Listed() }, new ReviewState(), audit);
        Assert.Equal(ArtifactMap.MethodsSentence(Listed()).Trim(), listed.MapShownAsList);

        var drawn = Listed();
        drawn.ShownAsList = null;
        Assert.Null(SystematicSelfCheck.Input(new PrismaReport { Artifact = drawn }, new ReviewState(), audit).MapShownAsList);
    }
}
