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

// The output the reviewer asked for (a flowchart, a concept map, a comparison table or a bullet list; ArtifactKinds
// gives each kind's label and default instruction for the form), built from the review's own findings after the
// synthesis. Every node label, table cell and bullet that cites a study is checked like a sentence of the report.
// Diagrams are described as nodes and edges and drawn in code (Mermaid for the page, TikZ for main.tex), so a model
// never writes diagram syntax. When no artifact could be built, Error says why, and the report says so instead of
// showing something invented.
//
// Every box is given the field its citations are on file under before boxes can be removed (issue #985), so a box keeps
// its verdicts when an earlier box goes; older runs use the box's position. A bullet that came from a concept map's box
// keeps that box's field. An edge's Check is what the link check found (ArtifactLinks): "supported" when a study cited
// by both boxes states the link, "reading" when none does and it is drawn dashed; LinksDropped counts the dashed links
// left out by the cap, and FigureLinksDropped the dashed links left out because one of their boxes holds a result
// figure (issue #1161: run 6e0e730a's dashed "Multi-hop inference with KGs achieves 99.02% test accuracy" handed an
// agent system's figure to another method), absent when there were none. DroppedBoxes lists the concept-map boxes left out in code because they were still not short
// concepts after the last try (issue #967), their links with them; DroppedLabels lists the link labels emptied because
// they still pointed to where something is reported (issue #1202), and FiguresTakenOut the result figures taken out of
// boxes because the answers or the discussion already gave them (issue #1131), absent when there were none. ShownAsList says why a map is shown as a list of its
// concepts (issue #986); then its texts are the bullets, and the nodes and links stay on file for the methods text.
// After the repair pass an element whose sentence was deleted is removed (a node with its edges, a bullet) and an
// emptied table cell shows a dash, so the table keeps its shape. A box the repair turned into something that is not a
// short concept is left out with the reason rather than drawn (issue #985: run 63e454a5's repair wrote a 14-word
// sentence into a box). Boxes that then name the same concept are merged, and a box left with no link because the box
// it linked to went is left out (ConceptBoxes, issue #1503). Runs from before each of these checks have the field empty or 0.
public class ArtifactNode
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Field { get; set; } = "";
}

public class ArtifactEdge
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Label { get; set; } = "";
    public string Check { get; set; } = "";
}

public class ReviewArtifact
{
    public string Kind { get; set; } = "";
    public string Requested { get; set; } = "";
    public string Instruction { get; set; } = "";
    public string Title { get; set; } = "";
    public string Caption { get; set; } = "";
    public List<ArtifactNode> Nodes { get; set; } = new();
    public List<ArtifactEdge> Edges { get; set; } = new();
    public List<string> Columns { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
    public List<string> Bullets { get; set; } = new();
    public string? Error { get; set; }
    public int LinksDropped { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int FigureLinksDropped { get; set; }
    public List<string> DroppedBoxes { get; set; } = new();
    public List<string> DroppedLabels { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? FiguresTakenOut { get; set; }
    public string? ShownAsList { get; set; }
    public List<string> BulletFields { get; set; } = new();
    public string Mermaid { get; set; } = "";

    [JsonIgnore] public bool IsDiagram => Kind is ArtifactKinds.Flowchart or ArtifactKinds.ConceptMap;

    public IEnumerable<(string Field, string Text)> CitableTexts()
    {
        if (ShownAsList == null)
            for (int i = 0; i < Nodes.Count; i++) yield return (NodeField(i), Nodes[i].Label);
        for (int r = 0; r < Rows.Count; r++)
            for (int c = 0; c < Rows[r].Count; c++) yield return ($"artifact-r{r + 1}c{c + 1}", Rows[r][c]);
        for (int i = 0; i < Bullets.Count; i++) yield return (BulletField(i), Bullets[i]);
    }

    public string NodeField(int i) => i < Nodes.Count && Nodes[i].Field.Length > 0 ? Nodes[i].Field : $"artifact-n{i + 1}";

    public string BulletField(int i) => i < BulletFields.Count ? BulletFields[i] : $"artifact-b{i + 1}";

    public void PinFields()
    {
        for (int i = 0; i < Nodes.Count; i++)
            if (Nodes[i].Field.Length == 0) Nodes[i].Field = $"artifact-n{i + 1}";
    }

    public void Compact()
    {
        var gone = Nodes.Where(n => string.IsNullOrWhiteSpace(n.Label)).Select(n => n.Id).ToHashSet();
        var linkedBefore = ConceptBoxes.Linked(this);
        Nodes.RemoveAll(n => gone.Contains(n.Id));
        Edges.RemoveAll(e => gone.Contains(e.From) || gone.Contains(e.To));
        ConceptBoxes.Merge(this, "after the citation repair, ");
        ConceptBoxes.DropUnlinked(this, linkedBefore, "after the citation repair, its links went with a box the repair removed");
        Bullets.RemoveAll(string.IsNullOrWhiteSpace);
        foreach (var row in Rows)
            for (int c = 0; c < row.Count; c++)
                if (string.IsNullOrWhiteSpace(row[c])) row[c] = "–";
    }

    public void SetText(string field, string text)
    {
        int node = Enumerable.Range(0, Nodes.Count).FirstOrDefault(i => NodeField(i) == field, -1);
        if (node >= 0)
        {
            if (Kind == ArtifactKinds.ConceptMap && text != Nodes[node].Label && !string.IsNullOrWhiteSpace(text)
                && ArtifactBuilder.ConceptBoxProblem(text) is { } problem)
            {
                DroppedBoxes.Add($"{text.Trim()} (after the citation repair, {problem})");
                text = "";
            }
            Nodes[node].Label = text;
            return;
        }
        var rc = Regex.Match(field, @"^artifact-r(\d+)c(\d+)$");
        if (rc.Success)
        {
            int r = int.Parse(rc.Groups[1].Value) - 1, c = int.Parse(rc.Groups[2].Value) - 1;
            if (r < Rows.Count && c < Rows[r].Count) Rows[r][c] = text;
            return;
        }
        var b = Regex.Match(field, @"^artifact-b(\d+)$");
        if (b.Success)
        {
            int i = int.Parse(b.Groups[1].Value) - 1;
            if (i < Bullets.Count) Bullets[i] = text;
        }
    }
}

public static class ArtifactKinds
{
    public const string None = "none";
    public const string Flowchart = "flowchart";
    public const string ConceptMap = "concept-map";
    public const string Table = "table";
    public const string Bullets = "bullets";
    public const string Custom = "custom";

    public static readonly IReadOnlyList<(string Key, string Label, string Instruction)> All = new[]
    {
        (ConceptMap, "Concept map of the themes", "Show the main concepts the literature discusses and how they relate to each other."),
        (Flowchart, "Flowchart of a process or framework", "Show, step by step, the process or framework the reviewed studies describe."),
        (Table, "Comparison table", "Compare the approaches or studies on the dimensions that matter most for the objective."),
        (Bullets, "Bullet-point list", "List the most important, evidence-backed recommendations for practice."),
        (Custom, "Custom (describe below)", ""),
        (None, "No artifact", ""),
    };

    public static string Normalize(string? kind) => All.Any(k => k.Key == kind) ? kind! : ConceptMap;
    public static string DefaultInstruction(string kind) => All.FirstOrDefault(k => k.Key == kind).Instruction ?? "";
}
