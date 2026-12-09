using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Keeps a concept map whole after its boxes change (issue #1503). In the Kozak run 4cbfe991 the model drew 14 linked
// boxes around two hubs. The citation repair then rewrote one hub into "Lower operational costs", the same concept as the
// box "Lower operating costs" that pointed at it, and turned the other hub into a list that is not a short concept, so it
// was left out with its six links and five boxes stood alone. Two boxes name the same concept when their words, without
// citations and small words, share the same stems (SameConcept). Merge moves a later box's links to the earlier box,
// leaves out links that now run from a box to itself or repeat another, and records the later box in DroppedBoxes. A box
// that had a link before and has none after a change is left out and recorded too, but only while at least half of the
// boxes keep a link: a map that is mostly unlinked is shown as a list of all its concepts instead (ArtifactMap).
public static class ConceptBoxes
{
    private static readonly Regex Words = new(@"[\p{L}\d]+", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly HashSet<string> Small = new(StringComparer.Ordinal) { "a", "an", "the", "of", "and", "or", "for", "in", "on", "to", "with", "s" };
    private const int StemLength = 6;

    public static string Key(string label)
    {
        var stems = Words.Matches(ArtifactLinks.Statement(label).ToLowerInvariant())
            .Select(m => m.Value).Where(w => !Small.Contains(w))
            .Select(w => w.Length > 3 && w.EndsWith('s') ? w[..^1] : w)
            .Select(w => w.Length > StemLength ? w[..StemLength] : w)
            .Distinct().OrderBy(w => w, StringComparer.Ordinal);
        return string.Join(" ", stems);
    }

    public static bool SameConcept(string a, string b) => Key(a) is { Length: > 0 } key && key == Key(b);

    public static string? SameConceptProblem(IEnumerable<(string Id, string Label)> boxes)
    {
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, label) in boxes)
        {
            string key = Key(label);
            if (key.Length == 0) continue;
            if (seen.TryGetValue(key, out var first))
                return $"the boxes \"{first}\" and \"{label}\" name the same concept; keep one box for it and give it the links of both.";
            seen[key] = label;
        }
        return null;
    }

    public static void Merge(ReviewArtifact artifact, string when)
    {
        if (artifact.Kind != ArtifactKinds.ConceptMap) return;
        var keeper = new Dictionary<string, ArtifactNode>(StringComparer.Ordinal);
        var into = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var node in artifact.Nodes)
        {
            string key = Key(node.Label);
            if (key.Length == 0) continue;
            if (keeper.TryGetValue(key, out var first))
            {
                into[node.Id] = first.Id;
                artifact.DroppedBoxes.Add($"{node.Label} ({when}the same concept as \"{first.Label}\", so its links were moved to that box)");
            }
            else keeper[key] = node;
        }
        if (into.Count == 0) return;
        artifact.Nodes.RemoveAll(n => into.ContainsKey(n.Id));
        foreach (var edge in artifact.Edges)
        {
            edge.From = into.GetValueOrDefault(edge.From, edge.From);
            edge.To = into.GetValueOrDefault(edge.To, edge.To);
        }
        var drawn = new HashSet<(string, string)>();
        artifact.Edges.RemoveAll(e => e.From == e.To || !drawn.Add((e.From, e.To)));
    }

    public static void DropUnlinked(ReviewArtifact artifact, IReadOnlySet<string> linkedBefore, string why)
    {
        if (artifact.Kind != ArtifactKinds.ConceptMap) return;
        var ends = artifact.Edges.SelectMany(e => new[] { e.From, e.To }).ToHashSet(StringComparer.Ordinal);
        var alone = artifact.Nodes.Where(n => !ends.Contains(n.Id) && linkedBefore.Contains(n.Id)).ToList();
        int linked = artifact.Nodes.Count(n => ends.Contains(n.Id));
        if (alone.Count == 0 || linked < 2 || linked * 2 < artifact.Nodes.Count) return;
        foreach (var node in alone) artifact.DroppedBoxes.Add($"{node.Label} ({why})");
        artifact.Nodes.RemoveAll(alone.Contains);
    }

    public static HashSet<string> Linked(ReviewArtifact artifact) =>
        artifact.Edges.SelectMany(e => new[] { e.From, e.To }).ToHashSet(StringComparer.Ordinal);
}
