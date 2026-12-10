using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The check of a diagram's links (issue #571). A link claims how two findings relate, so it is checked with the
// citation check (no repair) as the sentence "<from> <label> <to> [shared studies]" against the studies both boxes
// cite, which are the only ones that can state it; the sentence cites at most three, the citation rule of the report,
// and a box's label is read without its markers or closing full stop. The link is kept as a finding only when one of
// them supports it with a verbatim quote; otherwise it is drawn dashed, as the review's own reading. The link is never
// rewritten: the check only decides how it is drawn, and every decision (an ArtifactLinkCheck), with the verdicts it
// rests on, is written to artifact-links.json. Tables, lists and diagrams without links are left alone.
//
// A map keeps every supported link and at most MaxReading dashed links in the model's order (issue #680): a map that is
// mostly the review's own reading tells the reader little about the literature. The rest are taken out and marked with
// the reason; a box left without a link stays. Once checked, a link label names a relation, never a result, so a label
// with a result figure loses its whole text (issue #801), and a dashed link carries no citation and no "(review
// reading)" note, since the dash says it (issue #804); the model's own words stay on file. The sentence of the
// synthesis methods and the note under a diagram on how its links were drawn are written in code from the verdicts,
// since the model's caption is written before the check (issue #986); the methods sentence does not say "0 are
// supported". A dashed link with a box that holds a result figure at either end is taken out before the cap (issue
// #1161): no study states the link, so it would hand that box's measured figure to the other box, as run 6e0e730a's
// "Multi-hop inference with KGs achieves 99.02% test accuracy" did with an agent system's accuracy.
public sealed class ArtifactLinkCheck
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Label { get; set; } = "";
    public string Sentence { get; set; } = "";
    public List<int> SharedReferences { get; set; } = new();
    public string Check { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool Dropped { get; set; }
    public string DroppedReason { get; set; } = "";
    public List<CitationSupportResult> Verdicts { get; set; } = new();
}

public static class ArtifactLinks
{
    public const string Supported = "supported";
    public const string Reading = "reading";
    public const string FileName = "artifact-links.json";
    public const int MaxReading = 3;

    private static readonly Regex Marker = new(@"\s*\[\d+(?:\s*[,–-]\s*\d+)*\]", RegexOptions.Compiled);

    public static string Statement(string label) => Marker.Replace(label ?? "", "").Trim().TrimEnd('.', ';', ',').Trim();

    public static List<int> SharedReferences(ArtifactNode from, ArtifactNode to) =>
        CitationSupportChecker.ReferencesIn(from.Label).Intersect(CitationSupportChecker.ReferencesIn(to.Label)).OrderBy(r => r).ToList();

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
        DropFigureReading(artifact, pairs);
        CapReading(artifact, pairs);
        return decisions;
    }

    public static bool HoldsFigure(ReviewArtifact artifact, string id) =>
        artifact.Nodes.FirstOrDefault(n => n.Id == id) is { } node && ReviewWriter.ResultFigures(Statement(node.Label)).Count > 0;

    public static void DropFigureReading(ReviewArtifact artifact, IReadOnlyList<(ArtifactEdge Edge, ArtifactLinkCheck Decision)> pairs)
    {
        foreach (var (edge, decision) in pairs.Where(p => p.Edge.Check == Reading && !p.Decision.Dropped))
        {
            string? end = HoldsFigure(artifact, edge.To) ? edge.To : HoldsFigure(artifact, edge.From) ? edge.From : null;
            if (end == null) continue;
            decision.Dropped = true;
            decision.DroppedReason = $"No study states this link, and box {end} holds a result figure, so the dashed link would give that figure to the other box.";
            artifact.Edges.Remove(edge);
            artifact.FigureLinksDropped++;
        }
    }

    public static void CapReading(ReviewArtifact artifact, IReadOnlyList<(ArtifactEdge Edge, ArtifactLinkCheck Decision)> pairs)
    {
        int kept = 0;
        foreach (var (edge, decision) in pairs.Where(p => p.Edge.Check == Reading && !p.Decision.Dropped))
        {
            if (++kept <= MaxReading) continue;
            decision.Dropped = true;
            decision.DroppedReason = $"No study states this link, and a map keeps at most {MaxReading} links that are the review's own reading; this was the dashed link number {kept} in the model's order.";
            artifact.Edges.Remove(edge);
            artifact.LinksDropped++;
        }
    }

    private static readonly Regex ReadingNote = new(@"\s*\(\s*(?:the\s+)?review(?:'s|’s)?\s+(?:own\s+)?reading\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

    public const string FieldPrefix = "artifact-e";

    public static string Field(int edgeIndex) => $"{FieldPrefix}{edgeIndex + 1}";

    public static string MethodsSentence(ReviewArtifact? artifact)
    {
        if (artifact is not { Error: null } || !(artifact.IsDiagram || artifact.ShownAsList != null)) return "";
        if (artifact.Edges.Count == 0 || artifact.Edges.Any(e => e.Check.Length == 0)) return ArtifactMap.MethodsSentence(artifact);
        int supported = artifact.Edges.Count(e => e.Check == Supported), reading = artifact.Edges.Count - supported, figured = artifact.FigureLinksDropped;
        int left = artifact.LinksDropped + figured, all = artifact.Edges.Count + left;
        string links = all == 1 ? "Its one link" : $"Each of its {all} links";
        string outcome = reading == 0
            ? (all == 1 ? "it is supported." : "all are supported.")
            : supported == 0 && left == 0
                ? (reading == 1 ? "it is not supported, so it is drawn dashed as the review's own reading." : "none is supported, so all are drawn dashed as the review's own reading.")
                : supported == 0
                    ? $"none is supported, so all are the review's own reading, of which {reading} {(reading == 1 ? "is" : "are")} drawn dashed."
                : left == 0
                    ? $"{supported} {(supported == 1 ? "is" : "are")} supported, and the other {reading} {(reading == 1 ? "is" : "are")} drawn dashed as the review's own reading."
                    : $"{supported} {(supported == 1 ? "is" : "are")} supported, and the other {reading + left} {(reading + left == 1 ? "is" : "are")} the review's own reading, of which {reading} {(reading == 1 ? "is" : "are")} drawn dashed.";
        string capped = artifact.LinksDropped == 0 ? ""
            : $" A map keeps at most {MaxReading} such links, so the other {artifact.LinksDropped} {(artifact.LinksDropped == 1 ? "was" : "were")} left out of the diagram, in the order the model gave them.";
        string withFigure = figured == 0 ? ""
            : $" {(figured == 1 ? "One such link was" : $"{figured} such links were")} left out because a box at one end holds a result figure, which the link would give to the other box.";
        return $" {links} was checked as a sentence against the studies that both of its boxes cite, without repair; {outcome}{withFigure}{capped} The verdicts are in {FileName}." + ArtifactMap.MethodsSentence(artifact);
    }

    public static string DashedNote(ReviewArtifact? artifact) =>
        artifact is not { IsDiagram: true } ? ""
        : artifact.Edges.Any(e => e.Check == Reading) ? "Dashed links are the review's own reading: no single included study states them."
        : artifact.Edges.Count > 0 && artifact.Edges.All(e => e.Check == Supported) ? "Each link is stated by an included study."
        : "";

    public static async Task WriteAsync(string folder, List<ArtifactLinkCheck> decisions)
    {
        if (decisions.Count == 0) return;
        await File.WriteAllTextAsync(Path.Join(folder, FileName), JsonSerializer.Serialize(decisions, new JsonSerializerOptions { WriteIndented = true }));
    }
}
