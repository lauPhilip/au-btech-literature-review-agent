using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// The last step of a concept map once its links are checked (issue #986). Run 63e454a5 drew 16 boxes and 3 dashed
/// links, so 13 boxes stood alone, under a model-written caption saying the relations were drawn "only where a study
/// states them" while none was. The caption's claim about the links is now written in code from the link verdicts
/// (<see cref="ArtifactLinks.DashedNote"/>), and a map in which fewer than half of the boxes keep a link is shown as a
/// list of its concepts, which the methods text reports (<see cref="ArtifactLinks.MethodsSentence"/>).
/// </summary>
public static class ArtifactMap
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly Regex Sentences = new(@"(?<=[.!?])\s+", RegexOptions.Compiled, Timeout);
    private static readonly Regex AboutLinks = new(@"\b(?:relations?|relationships?|links?|linked|linking|arrows?|connections?|connected|edges?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, Timeout);
    private static readonly Regex ConceptMapWords = new(@"\bconcept\s+map\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, Timeout);

    /// <summary>Tidies the caption, then shows the map as a list when too few of its boxes keep a link. Other kinds are left as they are.</summary>
    public static void Finish(ReviewArtifact? artifact)
    {
        if (artifact is not { Error: null, Kind: ArtifactKinds.ConceptMap }) return;
        TidyCaption(artifact);
        ShowAsListIfUnlinked(artifact);
    }

    /// <summary>
    /// Leaves out the caption's sentences about the links: the model writes the caption before the links are checked,
    /// so what it says about them may not be true. The note under the figure says it from the verdicts. Public for unit tests.
    /// </summary>
    public static void TidyCaption(ReviewArtifact artifact)
    {
        var kept = Sentences.Split(artifact.Caption.Trim()).Where(s => s.Length > 0 && !AboutLinks.IsMatch(s));
        artifact.Caption = string.Join(" ", kept);
    }

    /// <summary>
    /// Shows the map as a list of its concepts when fewer than half of its boxes keep a link: such a map shows no
    /// relations, only boxes. The boxes become the bullets, each keeping the field its citations are on file under, and
    /// the nodes and links stay on file for the methods text. Public for unit tests.
    /// </summary>
    public static void ShowAsListIfUnlinked(ReviewArtifact artifact)
    {
        int boxes = artifact.Nodes.Count;
        if (boxes == 0) return;
        var ends = artifact.Edges.SelectMany(e => new[] { e.From, e.To }).ToHashSet();
        int linked = artifact.Nodes.Count(n => ends.Contains(n.Id));
        if (linked * 2 >= boxes) return;
        artifact.ShownAsList = $"only {linked} of its {boxes} boxes kept a link, and a map whose boxes mostly stand alone shows no relations";
        artifact.BulletFields = Enumerable.Range(0, boxes).Select(artifact.NodeField).ToList();
        artifact.Bullets = artifact.Nodes.Select(n => n.Label).ToList();
        artifact.Kind = ArtifactKinds.Bullets;
        artifact.Title = ConceptMapWords.Replace(artifact.Title, "Concepts");
        artifact.Caption = "The concepts of the requested concept map, shown as a list because too few of them kept a link.";
    }

    /// <summary>The sentence of the synthesis methods when the map is shown as a list; empty otherwise.</summary>
    public static string MethodsSentence(ReviewArtifact artifact) => artifact.ShownAsList == null ? ""
        : $" The concept map is shown as a list of its {artifact.Nodes.Count} concepts, because {artifact.ShownAsList}.";
}
