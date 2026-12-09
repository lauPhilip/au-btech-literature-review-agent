using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Builds the artifact (a flowchart, concept map, table or bullet list) from the checked results with one model call,
// validates the answer in code (AGENTS.md rule 1) and draws diagrams as Mermaid and, through ArtifactTikz, as TikZ.
// Every citation must be in the reference list, and the model's ids are replaced by our own; a repeated id keeps its
// first box. A concept-map box is a short concept of at most MaxConceptWords words without its markers, a noun phrase
// with no claim word (ReviewWriter.ThinOverclaimWord), with a citation only at its end and never without one (issues
// #967 and #986; run b0ead76c's box 9 was a whole sentence, and run 63e454a5 drew a box no study backs). Such a box is
// sent back, and on the last try it is left out and recorded in DroppedBoxes, but a map is never emptied in code. A
// link no single study states is the review's own reading and is drawn dashed (issue #571). A link label names a
// relation between its boxes; one that says where something is reported ("reported under", "described in", a word such
// as "under" or "see") is a pointer turned into a link, as run 71a8ec8c drew "adoption factors reported under" (issue
// #1202). It is sent back, and on the last try the label is emptied and recorded in DroppedLabels, so the link is checked
// as a plain relation. A diagram box that cites more than ReviewWriter.MaxReferencesPerSentence studies, and a
// concept-map box with no link, are sent back (issue #1161: boxes cited up to nine studies and four boxes stood alone);
// on the last try they are kept, so no box and no citation is lost in code. Two concept-map boxes that name the same
// concept are sent back, and on the last try merged in code (ConceptBoxes, issue #1503). A box that gives a result figure the answers
// or the discussion already give is sent back, and on the last try the figure is taken out of the box in code and
// recorded in FiguresTakenOut (issue #1131: run 6e46fb61 gave 92.3% in an answer and again in the map). If the artifact
// cannot be built, Error says so.
public static class ArtifactBuilder
{
    public const int MaxNodes = 16, MaxEdges = 24, MaxColumns = 6, MaxRows = 15, MaxBullets = 12;

    private sealed class Answer
    {
        public string? Format { get; set; }
        public string? Title { get; set; }
        public string? Caption { get; set; }
        public List<ArtifactNode>? Nodes { get; set; }
        public List<ArtifactEdge>? Edges { get; set; }
        public List<string>? Columns { get; set; }
        public List<List<string>>? Rows { get; set; }
        public List<string>? Bullets { get; set; }
    }

    private static string Shape(string kind) => kind switch
    {
        ArtifactKinds.ConceptMap =>
            $$"""{"title":"...","caption":"one sentence on what the diagram shows","nodes":[{"id":"A","label":"short concept [n]"}],"edges":[{"from":"A","to":"B","label":"optional short relation"}]}  (at most {{MaxNodes}} nodes and {{MaxEdges}} edges; {{ConceptBoxRule}})""",
        ArtifactKinds.Flowchart =>
            $$"""{"title":"...","caption":"one sentence on what the diagram shows","nodes":[{"id":"A","label":"short statement with [n]"}],"edges":[{"from":"A","to":"B","label":"optional short relation"}]}  (at most {{MaxNodes}} nodes and {{MaxEdges}} edges; node labels at most 15 words)""",
        ArtifactKinds.Table =>
            $$"""{"title":"...","caption":"one sentence on what the table compares","columns":["...","..."],"rows":[["cell with [n]","..."]]}  (2 to {{MaxColumns}} columns, at most {{MaxRows}} rows, every row as long as the columns)""",
        _ =>
            $$"""{"title":"...","caption":"one sentence on what the list contains","bullets":["one point with [n]"]}  (3 to {{MaxBullets}} bullets, each one or two sentences)""",
    };

    public static async Task<ReviewArtifact> BuildAsync(IChatCompletionService chat, string requested, string instruction,
        string objective, string results, string referenceList, int referenceCount, IReadOnlyCollection<string>? placedFigures = null)
    {
        var placed = (placedFigures ?? Array.Empty<string>()).OrderBy(f => f, StringComparer.Ordinal).ToList();
        var artifact = new ReviewArtifact { Requested = requested, Instruction = instruction };
        string formats = requested == ArtifactKinds.Custom
            ? $"Choose the format that best fits the reviewer's request and set \"format\" to one of: flowchart, concept-map, table, bullets. Then use the matching structure:\n- flowchart or concept-map: {Shape(ArtifactKinds.Flowchart)}\n- table: {Shape(ArtifactKinds.Table)}\n- bullets: {Shape(ArtifactKinds.Bullets)}"
            : $"Use this structure (\"format\" is \"{requested}\"):\n{Shape(requested)}";
        string what = requested switch
        {
            ArtifactKinds.Flowchart => "a flowchart: boxes are steps or stages, arrows show their order",
            ArtifactKinds.ConceptMap => "a concept map: boxes are short concepts, labelled arrows say how they relate",
            ArtifactKinds.Table => "a comparison table",
            ArtifactKinds.Bullets => "a bullet-point list",
            _ => "the artifact the reviewer describes",
        };

        string prompt = $$"""
            You are turning the results of a systematic literature review into {{what}}. The artifact summarises what the reviewed studies found; it is not new research.

            REVIEW OBJECTIVE: "{{objective}}"
            THE REVIEWER'S REQUEST FOR THE ARTIFACT: "{{(string.IsNullOrWhiteSpace(instruction) ? ArtifactKinds.DefaultInstruction(requested) : instruction)}}"
            {{PromptSafety.ReviewerInputNotice}}

            REFERENCE LIST (cite ONLY these numbers):
            {{referenceList}}

            RESULTS OF THE REVIEW (the only source you may use; every citation below has been checked against its paper):
            {{results}}
            {{PlacedFiguresBlock(placed)}}
            RULES:
            1. Build every element from the results above. Do not add facts, numbers or studies that are not in them.
            2. An element that states a finding ends with the citation the results give for it, for example "... [3]" or "... [2, 5]". Elements that only name a concept need no citation.
            3. Keep it focused on the reviewer's request; if the results cannot support the request, build the closest artifact they do support and say so in the caption.
            4. Plain text only inside the fields: no Markdown.
            5. (Diagrams) Draw a link only where one study states how the two boxes relate: both boxes cite that study, and it says so. A link that no study states is checked in code and drawn dashed as the review's own reading; at most three such links are kept and the rest are left out, so use them rarely. A link label names a relation in a few words (causes, improves, limits, is evaluated by): no numbers, no citation, no note such as "(review reading)" and never where something is reported ("reported under", a theme's name). Prefer fewer links that studies state to more links of your own.

            {{formats}}
            Respond ONLY with a valid minified JSON object that includes "format".
            """;

        try
        {
            var answer = await LlmJson.GetAsync<Answer>(chat, prompt, PrismaReviewEngine.JsonMode(0.2),
                (a, lastTry) => Validate(a, requested, referenceCount) ?? (lastTry ? null : ConceptBoxesProblem(a, requested) ?? LinkLabelsProblem(a)
                    ?? PlacedFigureProblem(a, placed) ?? BoxLoadProblem(a, requested) ?? SameConceptProblem(a, requested) ?? UnlinkedBoxProblem(a, requested)));
            string kind = requested == ArtifactKinds.Custom ? Normalize(a: answer.Format) : requested;
            artifact.Kind = kind;
            artifact.Title = Clean(answer.Title, 120);
            artifact.Caption = Clean(answer.Caption, 400);
            if (kind is ArtifactKinds.Flowchart or ArtifactKinds.ConceptMap)
            {
                var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var notConcepts = kind == ArtifactKinds.ConceptMap ? answer.Nodes!.Where(n => ConceptBoxProblem(n.Label) != null).ToList() : new();
                if (answer.Nodes!.Count - notConcepts.Count < 2) notConcepts.Clear();
                artifact.DroppedBoxes = notConcepts.Select(n => $"{Clean(n.Label, 200)} ({ConceptBoxProblem(n.Label)})").ToList();
                foreach (var node in answer.Nodes!.Except(notConcepts).Take(MaxNodes))
                {
                    string modelId = node.Id.Trim();
                    string id = $"n{ids.Count + 1}";
                    if (!ids.TryAdd(modelId, id)) continue;
                    artifact.Nodes.Add(new ArtifactNode { Id = id, Label = WithoutPlacedFigures(Clean(node.Label, 200), placed, artifact) });
                }
                foreach (var edge in (answer.Edges ?? new()).Take(MaxEdges))
                {
                    if (!ids.TryGetValue(edge.From.Trim(), out var from) || !ids.TryGetValue(edge.To.Trim(), out var to)) continue;
                    string label = Clean(edge.Label, 60);
                    if (LinkLabelProblem(label) is { } pointer) artifact.DroppedLabels.Add($"{label} ({pointer})");
                    artifact.Edges.Add(new ArtifactEdge { From = from, To = to, Label = LinkLabelProblem(label) == null ? label : "" });
                }
                ConceptBoxes.Merge(artifact, "");
            }
            else if (kind == ArtifactKinds.Table)
            {
                artifact.Columns = answer.Columns!.Select(c => Clean(c, 60)).ToList();
                artifact.Rows = answer.Rows!.Take(MaxRows).Select(r => r.Select(c => Clean(c, 300)).ToList()).ToList();
            }
            else
            {
                artifact.Bullets = answer.Bullets!.Take(MaxBullets).Select(b => Clean(b, 400)).Where(b => b.Length > 0).ToList();
            }
        }
        catch (Exception ex)
        {
            artifact.Error = $"The artifact could not be built from the results ({ex.GetType().Name}).";
        }
        return artifact;
    }

    private static string PlacedFiguresBlock(IReadOnlyList<string> placed) => placed.Count == 0 ? "" :
        $"\nRESULT FIGURES ALREADY GIVEN IN THE ANSWERS AND THE DISCUSSION: {string.Join(", ", placed)}. Put none of them in a box: name the concept or the finding without the figure.\n";

    private static Regex PlacedFigure(string key) => new(
        @"(?<![\p{L}\d.,])" + Regex.Escape(key.TrimEnd('%')) + (key.EndsWith('%') ? @"\s?(?:%|percent\b)" : @"(?![\d%]|[.,]\d|\s?(?:%|percent\b))"),
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static string? PlacedFigureProblem(Answer a, IReadOnlyList<string> placed)
    {
        if (placed.Count == 0) return null;
        foreach (var node in a.Nodes ?? new())
            foreach (var key in ReviewWriter.FigureKeys(node.Label ?? "").Where(placed.Contains))
                return $"the box \"{node.Label}\" gives {key}, which the answers or the discussion already give; name the concept without the figure.";
        return null;
    }

    private static string WithoutPlacedFigures(string label, IReadOnlyList<string> placed, ReviewArtifact artifact)
    {
        var keys = ReviewWriter.FigureKeys(label).Where(placed.Contains).ToList();
        if (keys.Count == 0) return label;
        string without = keys.Aggregate(label, (text, key) => PlacedFigure(key).Replace(text, ""));
        without = Regex.Replace(Regex.Replace(without, @"\s{2,}", " "), @"\s+(?=[,.;\]])|^\s+|\s+$", "");
        (artifact.FiguresTakenOut ??= new()).Add($"{string.Join(", ", keys)} from \"{label}\"");
        return without;
    }

    public const int MaxConceptWords = 8;

    public static readonly string ConceptBoxRule =
        $"every box label is a short concept of at most {MaxConceptWords} words, a noun phrase and never a sentence, with no claim words such as \"demonstrates\" or \"significantly\"; every box ends with the [n] of the study it comes from, at most three studies, and no citation stands inside a label; every box has at least one link";

    private static readonly Regex Words = new(@"[\p{L}\d][\p{L}\d'’-]*", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex InnerMarker = new(@"\[\s*\d+(?:\s*[,–-]\s*\d+)*\s*\](?=.*\p{L})", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string? ConceptBoxProblem(string? label)
    {
        string text = label ?? "";
        int words = Words.Matches(ArtifactLinks.Statement(InnerMarker.Replace(text, " "))).Count;
        if (words > MaxConceptWords) return $"the box \"{text.Trim()}\" has {words} words; a box names a concept in at most {MaxConceptWords} words, not a sentence";
        if (InnerMarker.IsMatch(text)) return $"the box \"{text.Trim()}\" has a citation inside it; a citation may only end a box";
        if (ReviewWriter.ThinOverclaimWord(text, testReported: false) is { } claim) return $"the box \"{text.Trim()}\" says \"{claim}\"; a box names a concept and claims no result";
        if (CitationSupportChecker.ReferencesIn(text).Count == 0) return $"the box \"{text.Trim()}\" cites no study; every box ends with the [n] of the study it comes from";
        return null;
    }

    private static readonly Regex PointerWord = new(@"\b(?:reported|described|detailed|discussed|covered|under|see)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string? LinkLabelProblem(string? label) =>
        PointerWord.Match(label ?? "") is { Success: true } word
            ? $"the link label \"{label!.Trim()}\" says \"{word.Value}\", which points to where something is reported; a link label names how the two boxes relate (causes, improves, limits, is evaluated by)"
            : null;

    private static string? LinkLabelsProblem(Answer a) =>
        (a.Edges ?? new()).Select(e => LinkLabelProblem(e.Label)).FirstOrDefault(p => p != null) is { } problem ? problem + ". Name the relation in every such label." : null;

    private static string? ConceptBoxesProblem(Answer a, string requested)
    {
        string kind = requested == ArtifactKinds.Custom ? Normalize(a.Format) : requested;
        if (kind != ArtifactKinds.ConceptMap) return null;
        return (a.Nodes ?? new()).Select(n => ConceptBoxProblem(n.Label)).FirstOrDefault(p => p != null) is { } problem
            ? problem + ". Shorten every such box to the concept it names." : null;
    }

    private static string? BoxLoadProblem(Answer a, string requested)
    {
        string kind = requested == ArtifactKinds.Custom ? Normalize(a.Format) : requested;
        if (kind is not (ArtifactKinds.ConceptMap or ArtifactKinds.Flowchart)) return null;
        foreach (var node in a.Nodes ?? new())
            if (CitationSupportChecker.ReferencesIn(node.Label ?? "").Distinct().Count() is var n && n > ReviewWriter.MaxReferencesPerSentence)
                return $"the box \"{node.Label}\" cites {n} studies; a box cites at most {ReviewWriter.MaxReferencesPerSentence}: keep the studies it comes from most directly, or split it into two concepts.";
        return null;
    }

    private static string? SameConceptProblem(Answer a, string requested) =>
        (requested == ArtifactKinds.Custom ? Normalize(a.Format) : requested) == ArtifactKinds.ConceptMap
            ? ConceptBoxes.SameConceptProblem((a.Nodes ?? new()).Select(n => (n.Id, n.Label))) : null;

    private static string? UnlinkedBoxProblem(Answer a, string requested)
    {
        string kind = requested == ArtifactKinds.Custom ? Normalize(a.Format) : requested;
        if (kind != ArtifactKinds.ConceptMap || a.Nodes is not { Count: > 1 }) return null;
        var linked = (a.Edges ?? new()).SelectMany(e => new[] { e.From?.Trim(), e.To?.Trim() }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var alone = a.Nodes.Where(n => !linked.Contains(n.Id?.Trim())).Select(n => $"\"{n.Label}\"").ToList();
        return alone.Count == 0 ? null
            : $"{(alone.Count == 1 ? "the box" : "the boxes")} {string.Join(", ", alone)} {(alone.Count == 1 ? "has" : "have")} no link; link each box to a box it relates to, or leave it out of the map.";
    }

    private static string Normalize(string? a) => a?.Trim().ToLowerInvariant() switch
    {
        "flowchart" => ArtifactKinds.Flowchart,
        "concept-map" or "concept map" or "conceptmap" => ArtifactKinds.ConceptMap,
        "table" => ArtifactKinds.Table,
        _ => ArtifactKinds.Bullets,
    };

    private static string? Validate(Answer a, string requested, int referenceCount)
    {
        string kind = requested == ArtifactKinds.Custom ? Normalize(a.Format) : requested;
        if (requested == ArtifactKinds.Custom && a.Format?.Trim().ToLowerInvariant() is not ("flowchart" or "concept-map" or "concept map" or "table" or "bullets"))
            return "format must be one of flowchart, concept-map, table, bullets.";
        IEnumerable<string> texts;
        if (kind is ArtifactKinds.Flowchart or ArtifactKinds.ConceptMap)
        {
            if (a.Nodes == null || a.Nodes.Count < 2) return "nodes must list at least two boxes.";
            if (a.Nodes.Count > MaxNodes) return $"use at most {MaxNodes} nodes.";
            if (a.Nodes.Any(n => string.IsNullOrWhiteSpace(n.Id) || string.IsNullOrWhiteSpace(n.Label))) return "every node needs an id and a label.";
            var ids = a.Nodes.Select(n => n.Id.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if ((a.Edges ?? new()).Any(e => !ids.Contains(e.From?.Trim() ?? "") || !ids.Contains(e.To?.Trim() ?? ""))) return "every edge must connect two node ids from the nodes list.";
            texts = a.Nodes.Select(n => n.Label);
        }
        else if (kind == ArtifactKinds.Table)
        {
            if (a.Columns == null || a.Columns.Count < 2 || a.Columns.Count > MaxColumns) return $"columns must have 2 to {MaxColumns} entries.";
            if (a.Rows == null || a.Rows.Count == 0) return "rows must not be empty.";
            if (a.Rows.Any(r => r == null || r.Count != a.Columns.Count)) return $"every row must have exactly {a.Columns.Count} cells.";
            texts = a.Rows.SelectMany(r => r);
        }
        else
        {
            if (a.Bullets == null || a.Bullets.Count(b => !string.IsNullOrWhiteSpace(b)) < 2) return "bullets must have at least two entries.";
            texts = a.Bullets;
        }
        var outside = texts.SelectMany(t => CitationSupportChecker.ReferencesIn(t ?? "")).Where(r => r < 1 || r > referenceCount).Distinct().ToList();
        return outside.Count > 0 ? $"citation numbers {string.Join(", ", outside)} are not in the reference list." : null;
    }

    private static string Clean(string? text, int max)
    {
        string t = ProseCleaner.Clean(text ?? "", "artifact").Text.Replace('\n', ' ').Trim();
        return t.Length > max ? t[..max].TrimEnd() + "…" : t;
    }

    public static string ToMermaid(ReviewArtifact a)
    {
        if (!a.IsDiagram || a.Nodes.Count == 0) return "";
        static string Q(string s) => s.Replace("\"", "'").Replace("#", "no. ").Replace(";", ",");
        var sb = new StringBuilder();
        sb.AppendLine(a.Kind == ArtifactKinds.Flowchart ? "flowchart TD" : "flowchart LR");
        foreach (var n in a.Nodes) sb.AppendLine($"    {n.Id}[\"{Q(n.Label)}\"]");
        foreach (var e in a.Edges)
        {
            string arrow = e.Check == ArtifactLinks.Reading ? "-.->" : "-->";
            sb.AppendLine(string.IsNullOrWhiteSpace(e.Label) ? $"    {e.From} {arrow} {e.To}" : $"    {e.From} {arrow}|\"{Q(e.Label)}\"| {e.To}");
        }
        return sb.ToString().TrimEnd();
    }

    public static string ToTikz(ReviewArtifact a, Func<string, string> escape) => ArtifactTikz.Draw(a, escape);
}
