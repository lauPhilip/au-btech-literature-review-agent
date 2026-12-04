using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

/// <summary>What the link check decided for one link of a diagram, with the verdicts it rests on (artifact-links.json).</summary>
public sealed class ArtifactLinkCheck
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>The link as the sentence that was checked: "&lt;from&gt; &lt;label&gt; &lt;to&gt; [shared studies]".</summary>
    public string Sentence { get; set; } = "";
    /// <summary>The studies cited by both boxes: the only ones that can state the link.</summary>
    public List<int> SharedReferences { get; set; } = new();
    /// <summary><see cref="ArtifactLinks.Supported"/> or <see cref="ArtifactLinks.Reading"/>.</summary>
    public string Check { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>True when the link was left out of the diagram because the map keeps at most <see cref="ArtifactLinks.MaxReading"/> dashed links; <see cref="Check"/> still says what the check found.</summary>
    public bool Dropped { get; set; }
    public string DroppedReason { get; set; } = "";
    public List<CitationSupportResult> Verdicts { get; set; } = new();
}

/// <summary>
/// The check of a diagram's links (issue #571). A link claims how two findings relate, so it is checked as the
/// sentence "&lt;from&gt; &lt;label&gt; &lt;to&gt;" against the studies both boxes cite. It is kept as a finding only when one of them
/// supports it with a verbatim quote; otherwise it is drawn dashed, as the review's own reading. The link is never
/// rewritten: the check only decides how it is drawn, and every decision is in artifact-links.json.
/// </summary>
public static class ArtifactLinks
{
    public const string Supported = "supported";
    public const string Reading = "reading";
    public const string FileName = "artifact-links.json";
    /// <summary>The most dashed links a map keeps (issue #680): a map that is mostly the review's own reading tells the reader little about the literature.</summary>
    public const int MaxReading = 3;

    private static readonly Regex Marker = new(@"\s*\[\d+(?:\s*[,–-]\s*\d+)*\]", RegexOptions.Compiled);

    /// <summary>The label of a box without its citation markers or closing full stop.</summary>
    public static string Statement(string label) => Marker.Replace(label ?? "", "").Trim().TrimEnd('.', ';', ',').Trim();

    /// <summary>The studies cited by both boxes of a link.</summary>
    public static List<int> SharedReferences(ArtifactNode from, ArtifactNode to) =>
        CitationSupportChecker.ReferencesIn(from.Label).Intersect(CitationSupportChecker.ReferencesIn(to.Label)).OrderBy(r => r).ToList();

    /// <summary>The link as one sentence, citing the shared studies (at most three, the citation rule of the report).</summary>
    public static string Sentence(ReviewArtifact artifact, ArtifactEdge edge, IReadOnlyList<int> shared)
    {
        var from = artifact.Nodes.First(n => n.Id == edge.From);
        var to = artifact.Nodes.First(n => n.Id == edge.To);
        string relation = string.IsNullOrWhiteSpace(edge.Label)
            ? (artifact.Kind == ArtifactKinds.Flowchart ? "leads to" : "is related to")
            : edge.Label.Trim();
        string cite = shared.Count == 0 ? "" : $" [{string.Join(", ", shared.Take(ReviewWriter.MaxReferencesPerSentence))}]";
        return $"{Statement(from.Label)} {relation} {Statement(to.Label)}{cite}.";
    }

    /// <summary>
    /// Checks every link of a diagram with the citation check (no repair), sets <see cref="ArtifactEdge.Check"/> and
    /// returns the decisions. Tables, lists and diagrams without links are left alone.
    /// </summary>
    public static async Task<List<ArtifactLinkCheck>> CheckAsync(IChatCompletionService chat, ReviewArtifact? artifact,
        IReadOnlyList<ReferencedPaper> papers, IReadOnlyDictionary<int, IReadOnlyList<string>> verifiedQuotes,
        int parallelism = 1, string review = CitationRepairer.DefaultReview, CheckCache? cache = null)
    {
        var decisions = new List<ArtifactLinkCheck>();
        if (artifact is not { Error: null, IsDiagram: true } || artifact.Edges.Count == 0) return decisions;
        var ids = artifact.Nodes.Select(n => n.Id).ToHashSet();
        var toCheck = new List<CitedSentence>();
        var decisionOf = new Dictionary<string, (ArtifactEdge Edge, ArtifactLinkCheck Decision)>();
        var pairs = new List<(ArtifactEdge Edge, ArtifactLinkCheck Decision)>();
        for (int i = 0; i < artifact.Edges.Count; i++)
        {
            var edge = artifact.Edges[i];
            if (!ids.Contains(edge.From) || !ids.Contains(edge.To)) continue;
            var shared = SharedReferences(artifact.Nodes.First(n => n.Id == edge.From), artifact.Nodes.First(n => n.Id == edge.To))
                .Take(ReviewWriter.MaxReferencesPerSentence).ToList();
            var decision = new ArtifactLinkCheck { From = edge.From, To = edge.To, Label = edge.Label, SharedReferences = shared, Sentence = Sentence(artifact, edge, shared) };
            decisions.Add(decision);
            pairs.Add((edge, decision));
            if (shared.Count == 0)
            {
                decision.Check = Reading;
                decision.Reason = "No study is cited by both boxes, so no single study can state this link.";
                edge.Check = Reading;
            }
            else
            {
                toCheck.Add(new CitedSentence(Field(i), 0, decision.Sentence, shared));
                decisionOf[Field(i)] = (edge, decision);
            }
        }

        var results = toCheck.Count == 0 ? new List<CitationSupportResult>()
            : await CitationSupportChecker.CheckAsync(chat, toCheck, papers, verifiedFindings: verifiedQuotes,
                parallelism: parallelism, secondCheck: true, review: review, cache: cache);
        foreach (var sentence in toCheck)
        {
            var (edge, decision) = decisionOf[sentence.Field];
            decision.Verdicts = results.Where(r => r.Field == sentence.Field).ToList();
            var support = decision.Verdicts.FirstOrDefault(r => r.Verdict == CitationSupportChecker.Supported && r.QuoteVerified);
            decision.Check = support != null ? Supported : Reading;
            decision.Reason = support != null
                ? $"Study [{support.Reference}], cited by both boxes, states the link."
                : "None of the studies cited by both boxes states the link with a quote found in its text.";
            edge.Check = decision.Check;
        }
        CapReading(artifact, pairs);
        return decisions;
    }

    /// <summary>
    /// Keeps every supported link and the first <see cref="MaxReading"/> dashed links in the model's order, and takes the
    /// rest out of the diagram; each dropped link is marked in its decision with the reason. A box left without a link
    /// stays as it is: nothing is added or removed here.
    /// </summary>
    public static void CapReading(ReviewArtifact artifact, IReadOnlyList<(ArtifactEdge Edge, ArtifactLinkCheck Decision)> pairs)
    {
        int kept = 0;
        foreach (var (edge, decision) in pairs.Where(p => p.Edge.Check == Reading))
        {
            if (++kept <= MaxReading) continue;
            decision.Dropped = true;
            decision.DroppedReason = $"No study states this link, and a map keeps at most {MaxReading} links that are the review's own reading; this was the dashed link number {kept} in the model's order.";
            artifact.Edges.Remove(edge);
            artifact.LinksDropped++;
        }
    }

    private static readonly Regex ReadingNote = new(@"\s*\(\s*(?:the\s+)?review(?:'s|’s)?\s+(?:own\s+)?reading\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Tidies what is printed on the links once they are checked; the model's own words stay in artifact-links.json.
    /// A link label names a relation, never a result, so a label with a result figure loses its whole text (cutting the
    /// number out would leave half a sentence), and the figures stay for the places the report allows them (issue #801).
    /// A dashed link is the review's own reading, so its label carries no citation and no "(review reading)" note: the
    /// dash says it (issue #804). Public for unit tests.
    /// </summary>
    public static void TidyLabels(ReviewArtifact? artifact)
    {
        if (artifact is not { IsDiagram: true }) return;
        foreach (var edge in artifact.Edges)
        {
            string label = ReadingNote.Replace(edge.Label ?? "", "");
            if (edge.Check == Reading) label = Marker.Replace(label, "");
            label = label.Trim().TrimEnd(',', ';').Trim();
            edge.Label = ReviewWriter.ResultFigures(label).Count > 0 ? "" : label;
        }
    }

    /// <summary>The field name a link's verdicts are recorded under.</summary>
    public static string Field(int edgeIndex) => $"artifact-e{edgeIndex + 1}";

    /// <summary>
    /// The sentence of the synthesis methods on what was checked in a diagram, written from the link decisions;
    /// empty for tables, lists and runs from before the link check.
    /// </summary>
    public static string MethodsSentence(ReviewArtifact? artifact)
    {
        if (artifact is not { Error: null } || !(artifact.IsDiagram || artifact.ShownAsList != null)) return "";
        if (artifact.Edges.Count == 0 || artifact.Edges.Any(e => e.Check.Length == 0)) return ArtifactMap.MethodsSentence(artifact);
        int supported = artifact.Edges.Count(e => e.Check == Supported), reading = artifact.Edges.Count - supported, all = artifact.Edges.Count + artifact.LinksDropped;
        string links = all == 1 ? "Its one link" : $"Each of its {all} links";
        string outcome = reading == 0
            ? (all == 1 ? "it is supported." : "all are supported.")
            : supported == 0 && artifact.LinksDropped == 0
                ? (reading == 1 ? "it is not supported, so it is drawn dashed as the review's own reading." : "none is supported, so all are drawn dashed as the review's own reading.")
                : supported == 0
                    // Issue #986: "0 are supported, and the other 11 are ..." read oddly when no link is supported.
                    ? $"none is supported, so all are the review's own reading, of which {reading} {(reading == 1 ? "is" : "are")} drawn dashed."
                : artifact.LinksDropped == 0
                    ? $"{supported} {(supported == 1 ? "is" : "are")} supported, and the other {reading} {(reading == 1 ? "is" : "are")} drawn dashed as the review's own reading."
                    : $"{supported} {(supported == 1 ? "is" : "are")} supported, and the other {reading + artifact.LinksDropped} {(reading + artifact.LinksDropped == 1 ? "is" : "are")} the review's own reading, of which {reading} {(reading == 1 ? "is" : "are")} drawn dashed.";
        string capped = artifact.LinksDropped == 0 ? ""
            : $" A map keeps at most {MaxReading} such links, so the other {artifact.LinksDropped} {(artifact.LinksDropped == 1 ? "was" : "were")} left out of the diagram, in the order the model gave them.";
        return $" {links} was checked as a sentence against the studies that both of its boxes cite, without repair; {outcome}{capped} The verdicts are in {FileName}." + ArtifactMap.MethodsSentence(artifact);
    }

    /// <summary>
    /// The note under a diagram on how its links were drawn, written from the verdicts, since the model's caption is
    /// written before the check (issue #986); empty when no link was checked.
    /// </summary>
    public static string DashedNote(ReviewArtifact? artifact) =>
        artifact is not { IsDiagram: true } ? ""
        : artifact.Edges.Any(e => e.Check == Reading) ? "Dashed links are the review's own reading: no single included study states them."
        : artifact.Edges.Count > 0 && artifact.Edges.All(e => e.Check == Supported) ? "Each link is stated by an included study."
        : "";

    /// <summary>Writes the decisions to artifact-links.json in the run folder (nothing when there are none).</summary>
    public static async Task WriteAsync(string folder, List<ArtifactLinkCheck> decisions)
    {
        if (decisions.Count == 0) return;
        await File.WriteAllTextAsync(Path.Join(folder, FileName), JsonSerializer.Serialize(decisions, new JsonSerializerOptions { WriteIndented = true }));
    }
}
