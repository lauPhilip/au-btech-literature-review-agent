using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Future research framed with EPICOT (issue #850; Brown et al., BMJ 2006): a recommendation for research is useful when
// it names the gap exactly, so each point gives the state of the Evidence, the Population, the Intervention or
// exposure, the Comparison, the Outcome and the Time frame, those that apply. The model writes the points as JSON; code
// checks that each names at least a population or setting and an outcome, in its own sentence too (two texts share a
// word of four letters or more, compared on its first five letters), sends the answer back once, then keeps it and says
// so in the writing notes. The paragraph of the paper is the points' sentences, joined in code; an answer without
// points keeps the paragraph it gave.
//
// The paragraph is what was checked and what a reviewer may edit, so a point whose sentence it no longer holds word for
// word (emphasis marks aside) is not kept as data either. Parts are trimmed, an empty part is null, and a point without
// a sentence is left out. A point must be a whole sentence (issue #1304): one that opens on a question word, after an
// optional "Within <theme>," ("Within X, whether the gap ... reflects ..."), is not itself a question and has no word
// that could carry the main clause ("remains", "is", "should", "needs" and the like) has no main verb, nor has one
// without any verb. The checks are public for unit tests.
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

    private static string FutureRequirement(WritingProfile profile) => !profile.EpicotPoints
        ? $"\"futureResearch\": one paragraph on {profile.FutureResearchPart}: the open questions and missing kinds of study the results show, each tied by name to the theme it comes from. A proposal is the review's own reading and takes no citation: say what study is missing, not again what the {profile.Sources} found."
        : $"\"futureResearchPoints\": one to four points on {profile.FutureResearchPart}: the open questions and missing kinds of study the results show, each tied by name to the theme it comes from. " +
          "Frame each point with EPICOT (Brown et al., BMJ 2006). \"point\" is one sentence that names the gap, the population or setting and the outcome in plain words. Then, each in a few words: " +
          "\"evidence\" (the state of the evidence now, for example few studies, low certainty or none), \"population\" (who or which setting; always give it), \"intervention\" (the intervention or exposure), \"comparison\", " +
          "\"outcome\" (what is measured; always give it) and \"timeFrame\" (follow-up or duration). Leave a part empty when it does not apply. " +
          $"A proposal is the review's own reading and takes no citation: say what study is missing, not again what the {profile.Sources} found.";

    private static string FutureField(WritingProfile profile) => !profile.EpicotPoints ? "\"futureResearch\":\"...\""
        : "\"futureResearchPoints\":[{\"point\":\"...\",\"evidence\":\"...\",\"population\":\"...\",\"intervention\":\"\",\"comparison\":\"\",\"outcome\":\"...\",\"timeFrame\":\"\"}]";

    private static ClosingAnswer ComposeFuture(ClosingAnswer a)
    {
        var sentences = (a.FutureResearchPoints ?? new()).Select(p => p.Point?.Trim()).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        if (sentences.Count > 0) a.FutureResearch = string.Join(" ", sentences);
        return a;
    }

    private static List<FuturePoint> Trimmed(IEnumerable<FuturePoint>? points)
    {
        static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        return (points ?? Array.Empty<FuturePoint>()).Where(p => !string.IsNullOrWhiteSpace(p.Point))
            .Select(p => new FuturePoint { Point = T(p.Point), Evidence = T(p.Evidence), Population = T(p.Population), Intervention = T(p.Intervention),
                Comparison = T(p.Comparison), Outcome = T(p.Outcome), TimeFrame = T(p.TimeFrame) })
            .ToList();
    }

    public static List<FuturePoint> PointsIn(IEnumerable<FuturePoint>? points, string? paragraph)
    {
        if (string.IsNullOrWhiteSpace(paragraph)) return new();
        string text = MethodsSectionWriter.StripMarkdownEmphasis(paragraph);
        return (points ?? Array.Empty<FuturePoint>())
            .Where(p => !string.IsNullOrWhiteSpace(p.Point) && text.Contains(MethodsSectionWriter.StripMarkdownEmphasis(p.Point.Trim()), StringComparison.Ordinal))
            .ToList();
    }

    private static bool ShareWord(string a, string b)
    {
        static HashSet<string> Words(string t) => Regex.Matches(t.ToLowerInvariant(), @"[a-z]{4,}", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(m => m.Value.Length > 5 ? m.Value[..5] : m.Value).ToHashSet();
        return Words(a).Overlaps(Words(b));
    }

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
            if (QuestionFragment(p.Point!))
                return $"{name} is not a whole sentence: it opens on \"whether\", \"how\" or another question word and has no main verb. Write it as a sentence, such as \"Research should test whether ...\".";
            if (!ShareWord(p.Population!, p.Point!) || !ShareWord(p.Outcome!, p.Point!))
                return $"{name} does not say its population or setting and its outcome in its own sentence; write them into \"point\" in the words you gave for \"population\" and \"outcome\".";
        }
        return null;
    }

    private static readonly Regex QuestionOpening = new(
        @"^(?:(?:within|in|for|under|across|among|on|beyond|regarding)\b[^,]{0,160},\s*)?(?:and\s+)?(?:whether|how|why|the\s+extent\s+to\s+which|to\s+what\s+extent)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MainVerb = new(
        @"\b(?:remains?|is|are|was|were|should|must|needs?|requires?|deserves?|warrants?|merits?|calls\s+for|has|have)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool QuestionFragment(string point)
    {
        string text = point.Trim();
        return QuestionOpening.IsMatch(text) && !text.EndsWith('?') && !MainVerb.IsMatch(text) || !FindingCheck.HasVerb(text);
    }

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
