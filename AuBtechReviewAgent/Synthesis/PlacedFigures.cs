
using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The result figures already placed in the paper, kept in code as each section is accepted (issue #1128). A figure from
// the results belongs in one theme, the abstract and at most one place after the results (issues #452 and #939). The
// self-check found repeats in the benchmark runs of 7 December 2026 (75 and 95 in two themes, 0.0821 in the discussion
// and an answer), because each theme was written without knowing what another had used. The list tells a writing step
// which figures are taken and where, and a theme that gives one another theme already gives is sent back on the soft
// path, as the citation-load rule is. It is told to state the finding without the figure, never to point to the other
// theme instead, since that wording made pointer sentences that named the wrong theme (issue #1190). A figure is what
// ReviewWriter.FigureKeys reads (a figure with its percent sign, #1184), the same reading the self-check uses, so the review's own counts (the facts) and
// years are never figures. The first section to give a figure keeps it; themes are written in parallel, but they start
// in theme order. Several themes may place figures at once, so the list is locked.
public sealed class PlacedFigures
{
    private readonly List<(string Figure, string Where)> _placed = new();
    private readonly string _facts;

    public PlacedFigures(string facts = "") => _facts = facts ?? "";

    public static PlacedFigures ForThemes(ReviewEvidence evidence) =>
        new(evidence.BaseFacts + "\n" + string.Join("\n", evidence.Themes.Select(t => t.Facts)));

    public static PlacedFigures Of(string facts, IEnumerable<(string Where, string Text)> parts)
    {
        var placed = new PlacedFigures(facts);
        foreach (var (where, text) in parts) placed.Place(where, text);
        return placed;
    }

    public void Place(string where, string? text)
    {
        var figures = ReviewWriter.FigureKeys(text ?? "", _facts).OrderBy(n => n, StringComparer.Ordinal).ToList();
        lock (_placed)
            foreach (var figure in figures.Where(f => !_placed.Any(p => p.Figure == f)))
                _placed.Add((figure, where));
    }

    public IReadOnlyList<(string Figure, string Where)> Placed(string? except = null, IReadOnlySet<string>? within = null)
    {
        lock (_placed)
            return _placed.Where(p => p.Where != except && (within == null || within.Contains(p.Figure))).ToList();
    }

    public string Block(string heading, string? except = null, IReadOnlySet<string>? within = null)
    {
        var placed = Placed(except, within);
        if (placed.Count == 0) return "";
        var lines = placed.GroupBy(p => p.Where).Select(g => $"- {g.Key}: {string.Join(", ", g.Select(p => p.Figure))}");
        return $"\n\n{heading}:\n{string.Join("\n", lines)}";
    }

    public string? RepeatProblem(string where, string? text, string part)
    {
        var placed = Placed(where).ToDictionary(p => p.Figure, p => p.Where);
        var repeated = ReviewWriter.FigureKeys(text ?? "", _facts).Where(placed.ContainsKey).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (repeated.Count == 0) return null;
        string list = string.Join(", ", repeated.Select(n => $"{n} (given under \"{placed[n]}\")"));
        return $"{part} gives {(repeated.Count == 1 ? "a result figure" : "result figures")} another theme already gives: {list}. " +
               "A figure from the results belongs in one theme: leave it out here and state the finding without it. Never point to that theme in its place; a sentence that only says where a finding is reported tells the reader nothing.";
    }
}
