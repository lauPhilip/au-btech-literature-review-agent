using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issues #985 and #986, from run 63e454a5: the citation repair wrote a 14-word sentence into a concept-map box, and a
/// map with no supported link drew 16 boxes and 3 dashed links under a caption saying relations came from the studies.
/// </summary>
public class ArtifactMapTests
{
    private const string RepairedBox = "MARL-based behavioral simulation [1] is highlighted as a key agentic AI approach for automotive verification.";

    private static ReviewArtifact Map(int boxes, params (int From, int To, string Check)[] links) => new()
    {
        Kind = ArtifactKinds.ConceptMap,
        Requested = ArtifactKinds.ConceptMap,
        Title = "Concept map of safety mechanisms",
        Caption = "The main concepts of the review. Relations are drawn only where a study states them.",
        Nodes = Enumerable.Range(1, boxes).Select(i => new ArtifactNode { Id = $"n{i}", Label = $"Concept {i} [1]" }).ToList(),
        Edges = links.Select(l => new ArtifactEdge { From = $"n{l.From}", To = $"n{l.To}", Label = "shapes", Check = l.Check }).ToList(),
    };

    [Fact]
    public void ARepairThatIsNotAShortConceptLeavesTheBoxOutAndTheOtherBoxesKeepTheirFields()
    {
        var map = Map(3);
        map.PinFields();
        map.SetText("artifact-n1", "Concept 1 [2]");
        map.SetText("artifact-n2", RepairedBox);
        map.SetText("artifact-n3", "Concept 3 [1]");
        map.Compact();

        Assert.Equal(new[] { "Concept 1 [2]", "Concept 3 [1]" }, map.Nodes.Select(n => n.Label));
        var dropped = Assert.Single(map.DroppedBoxes);
        Assert.StartsWith(RepairedBox + " (after the citation repair, the box", dropped);
        Assert.Contains("words", dropped);
        // The third box is still on file under its own field, not under the removed box's.
        Assert.Equal(new[] { "artifact-n1", "artifact-n3" }, map.CitableTexts().Select(t => t.Field));
    }

    [Fact]
    public void OnlyARepairedConceptMapBoxIsCheckedAndOlderRunsUseThePosition()
    {
        var unchanged = Map(2);
        unchanged.Nodes[0].Label = "An unrepaired box that the builder kept because a map is never emptied [1]";
        unchanged.SetText("artifact-n1", unchanged.Nodes[0].Label);
        Assert.Empty(unchanged.DroppedBoxes);

        var flowchart = Map(2);
        flowchart.Kind = ArtifactKinds.Flowchart;
        flowchart.SetText("artifact-n2", RepairedBox);
        Assert.Equal(RepairedBox, flowchart.Nodes[1].Label);

        Assert.Equal("artifact-n2", Map(2).NodeField(1));
    }

    [Fact]
    public void TheCaptionLosesWhatTheModelSaidAboutTheLinks()
    {
        var map = Map(2, (1, 2, ArtifactLinks.Reading));
        ArtifactMap.TidyCaption(map);
        Assert.Equal("The main concepts of the review.", map.Caption);
        Assert.Equal("Dashed links are the review's own reading: no single included study states them.", ArtifactLinks.DashedNote(map));
        Assert.Equal("Each link is stated by an included study.", ArtifactLinks.DashedNote(Map(2, (1, 2, ArtifactLinks.Supported))));
        Assert.Equal("", ArtifactLinks.DashedNote(Map(2, (1, 2, ""))));
    }

    [Fact]
    public void AMapWhoseBoxesMostlyStandAloneIsShownAsAListAndTheMethodsSayWhy()
    {
        // Run 63e454a5: 16 boxes, 11 links checked, none supported, 3 dashed ones kept touching 4 boxes.
        var map = Map(16, (1, 2, ArtifactLinks.Reading), (2, 3, ArtifactLinks.Reading), (3, 4, ArtifactLinks.Reading));
        map.LinksDropped = 8;
        map.PinFields();
        ArtifactMap.Finish(map);

        Assert.Equal(ArtifactKinds.Bullets, map.Kind);
        Assert.False(map.IsDiagram);
        Assert.Equal("Concepts of safety mechanisms", map.Title);
        Assert.Equal(16, map.Bullets.Count);
        Assert.Equal(map.Nodes.Select((_, i) => $"artifact-n{i + 1}"), map.CitableTexts().Select(t => t.Field));
        Assert.Equal("", ArtifactBuilder.ToMermaid(map));
        Assert.Equal("", ArtifactLinks.DashedNote(map));
        Assert.DoesNotContain("Relations", map.Caption);

        string methods = ArtifactLinks.MethodsSentence(map);
        Assert.Contains("Each of its 11 links was checked", methods);
        Assert.Contains("none is supported, so all are the review's own reading, of which 3 are drawn dashed.", methods);
        Assert.DoesNotContain("the other 11", methods);
        Assert.EndsWith("The concept map is shown as a list of its 16 concepts, because only 4 of its 16 boxes kept a link, and a map whose boxes mostly stand alone shows no relations.", methods);
    }

    [Fact]
    public void AMapWithHalfItsBoxesLinkedStaysAMap()
    {
        var map = Map(4, (1, 2, ArtifactLinks.Supported));
        ArtifactMap.Finish(map);
        Assert.Equal(ArtifactKinds.ConceptMap, map.Kind);
        Assert.Null(map.ShownAsList);
        Assert.Equal("", ArtifactMap.MethodsSentence(map));

        var flowchart = Map(4);
        flowchart.Kind = ArtifactKinds.Flowchart;
        ArtifactMap.Finish(flowchart);
        Assert.Equal(ArtifactKinds.Flowchart, flowchart.Kind);
    }
}
