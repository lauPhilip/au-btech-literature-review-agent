using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// Future research framed with EPICOT (issue #850; Brown et al., BMJ 2006): a recommendation for research is useful when it
/// names the gap exactly, so each point gives the state of the Evidence, the Population, the Intervention or exposure, the
/// Comparison, the Outcome and the Time frame, those that apply. The model writes the points as JSON; code checks that each
/// names at least a population or setting and an outcome, in its own words too, sends the answer back once, then keeps it and
/// says so in the writing notes. The paragraph of the paper is the points' sentences, joined in code.
/// </summary>
public static partial class ReviewWriter
{
    private sealed class ClosingAnswer
    {
        public string? Limitations { get; set; }
        public string? Implications { get; set; }
        public string? FutureResearch { get; set; }
        public List<FuturePoint>? FutureResearchPoints { get; set; }
        public string? Conclusion { get; set; }
        public List<string>? Answers { get; set; }
    }

    /// <summary>One point of future research: the sentence the paper prints and the EPICOT parts that apply to it.</summary>
    public sealed class FuturePoint
    {
        public string? Point { get; set; }
        public string? Evidence { get; set; }
        public string? Population { get; set; }
        public string? Intervention { get; set; }
        public string? Comparison { get; set; }
        public string? Outcome { get; set; }
        public string? TimeFrame { get; set; }
    }

    /// <summary>The prompt's third requirement: the paragraph as before, or the EPICOT points for a review that asks for them.</summary>
    private static string FutureRequirement(WritingProfile profile) => !profile.EpicotPoints
        ? $"\"futureResearch\": one paragraph on {profile.FutureResearchPart}: the open questions and missing kinds of study the results show, each tied by name to the theme it comes from. A proposal is the review's own reading and takes no citation: say what study is missing, not again what the {profile.Sources} found."
        : $"\"futureResearchPoints\": one to four points on {profile.FutureResearchPart}: the open questions and missing kinds of study the results show, each tied by name to the theme it comes from. " +
          "Frame each point with EPICOT (Brown et al., BMJ 2006). \"point\" is one sentence that names the gap, the population or setting and the outcome in plain words. Then, each in a few words: " +
          "\"evidence\" (the state of the evidence now, for example few studies, low certainty or none), \"population\" (who or which setting; always give it), \"intervention\" (the intervention or exposure), \"comparison\", " +
          "\"outcome\" (what is measured; always give it) and \"timeFrame\" (follow-up or duration). Leave a part empty when it does not apply. " +
          $"A proposal is the review's own reading and takes no citation: say what study is missing, not again what the {profile.Sources} found.";

    /// <summary>The JSON field the answer template shows for the future research.</summary>
    private static string FutureField(WritingProfile profile) => !profile.EpicotPoints ? "\"futureResearch\":\"...\""
        : "\"futureResearchPoints\":[{\"point\":\"...\",\"evidence\":\"...\",\"population\":\"...\",\"intervention\":\"\",\"comparison\":\"\",\"outcome\":\"...\",\"timeFrame\":\"\"}]";

    /// <summary>The paragraph of the paper from the points' sentences; an answer without points keeps the paragraph it gave.</summary>
    private static ClosingAnswer ComposeFuture(ClosingAnswer a)
    {
        var sentences = (a.FutureResearchPoints ?? new()).Select(p => p.Point?.Trim()).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        if (sentences.Count > 0) a.FutureResearch = string.Join(" ", sentences);
        return a;
    }

    /// <summary>The points with every part trimmed and an empty part as null, those without a sentence left out.</summary>
    private static List<FuturePoint> Trimmed(IEnumerable<FuturePoint>? points)
    {
        static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        return (points ?? Array.Empty<FuturePoint>()).Where(p => !string.IsNullOrWhiteSpace(p.Point))
            .Select(p => new FuturePoint { Point = T(p.Point), Evidence = T(p.Evidence), Population = T(p.Population), Intervention = T(p.Intervention),
                Comparison = T(p.Comparison), Outcome = T(p.Outcome), TimeFrame = T(p.TimeFrame) })
            .ToList();
    }

    /// <summary>
    /// The points whose sentence the paragraph still holds, word for word apart from emphasis marks. The paragraph is what was
    /// checked and what a reviewer may edit, so a point it no longer holds is not kept as data either. Public for unit tests.
    /// </summary>
    public static List<FuturePoint> PointsIn(IEnumerable<FuturePoint>? points, string? paragraph)
    {
        if (string.IsNullOrWhiteSpace(paragraph)) return new();
        string text = MethodsSectionWriter.StripMarkdownEmphasis(paragraph);
        return (points ?? Array.Empty<FuturePoint>())
            .Where(p => !string.IsNullOrWhiteSpace(p.Point) && text.Contains(MethodsSectionWriter.StripMarkdownEmphasis(p.Point.Trim()), StringComparison.Ordinal))
            .ToList();
    }

    /// <summary>Whether two texts share a word of four letters or more, compared on its first five letters.</summary>
    private static bool ShareWord(string a, string b)
    {
        static HashSet<string> Words(string t) => Regex.Matches(t.ToLowerInvariant(), @"[a-z]{4,}", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(m => m.Value.Length > 5 ? m.Value[..5] : m.Value).ToHashSet();
        return Words(a).Overlaps(Words(b));
    }

    /// <summary>Why the future-research points cannot be kept as they are, or null: each names a population or setting and an outcome, and says so in its own sentence. Public for unit tests.</summary>
    public static string? FuturePointsProblem(IReadOnlyList<FuturePoint>? points, WritingProfile? profile = null)
    {
        if (profile is { EpicotPoints: false }) return null;
        if (points is not { Count: > 0 }) return "futureResearchPoints must list one to four points, each with its EPICOT parts (Brown et al., BMJ 2006).";
        if (points.Count > 4) return $"futureResearchPoints lists {points.Count} points; give the one to four that matter most.";
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            string name = string.IsNullOrWhiteSpace(p.Point) ? $"point {i + 1}" : $"\"{p.Point.Trim()}\"";
            if (string.IsNullOrWhiteSpace(p.Point)) return $"point {i + 1} of futureResearchPoints has no \"point\" sentence.";
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(p.Population)) missing.Add("the population or setting (\"population\")");
            if (string.IsNullOrWhiteSpace(p.Outcome)) missing.Add("the outcome (\"outcome\")");
            if (missing.Count > 0) return $"{name} does not name {string.Join(" or ", missing)}; each future-research point names at least a population or setting and an outcome (EPICOT).";
            if (!ShareWord(p.Population!, p.Point!) || !ShareWord(p.Outcome!, p.Point!))
                return $"{name} does not say its population or setting and its outcome in its own sentence; write them into \"point\" in the words you gave for \"population\" and \"outcome\".";
        }
        return null;
    }

    /// <summary>A check on the points that returns its problem the first time only, so they are sent back once and then kept.</summary>
    private static Func<List<FuturePoint>?, string?> FuturePointsOnce(WritingProfile profile)
    {
        bool sent = false;
        return points =>
        {
            if (sent || FuturePointsProblem(points, profile) is not { } problem) return null;
            sent = true;
            return problem;
        };
    }
}
