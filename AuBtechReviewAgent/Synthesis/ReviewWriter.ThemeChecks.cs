using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// Checks on a theme subsection's own sentences (issues #945 and #946, run 07eda61c). The theme "Safety and
/// Fault-Tolerance Mechanisms" ended on two sentences that said one gap twice for the same study ("... identifies a design
/// gap in combining local-first deployment with enterprise-grade security [4]. The remaining gap is that no framework
/// pairs local-first deployment with enterprise-grade security ... [4]."), and the theme "Evaluation Methods and
/// Evidence" wrote "Real-tool risk profiles are reported by [5], and test coverage improvements are reported by [3]",
/// which names no finding. Both checks are soft in the theme call and share its budget, so no theme is lost to them.
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>The theme prompt's rule that a finding is said once (issue #945).</summary>
    public static string SayItOnceRule(WritingProfile profile) =>
        $"Say each finding once: never follow a sentence with one that says it again for the same {profile.Source} in other words " +
        $"(\"[4] identifies a gap in combining X with Y. The remaining gap is that no framework combines X with Y [4].\"); give what the second sentence adds, or leave it out.";

    /// <summary>Two neighbouring sentences repeat each other when they share a run of at least this many words...</summary>
    public const int RepeatedRunWords = 6;

    private static readonly Regex AnyNumber = new(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);

    /// <summary>
    /// The first sentence that says again what the sentence just before it in the same paragraph says, for the same
    /// sources, as a message, or null (issue #945). It cites exactly the sources the sentence before it cites, adds no
    /// figure that sentence lacks, and either tells that sentence's finding again (<see cref="RetoldSources"/>) or repeats a
    /// run of <see cref="RepeatedRunWords"/> of its words. Public for unit tests.
    /// </summary>
    public static string? RepeatedNeighbourProblem(string? text, string part)
    {
        foreach (var paragraph in Regex.Split((text ?? "").Trim(), @"\n\s*\n"))
        {
            var sentences = CitationSupportChecker.SplitSentences(paragraph);
            for (int i = 1; i < sentences.Count; i++)
            {
                string earlier = sentences[i - 1], later = sentences[i];
                var refs = CitationSupportChecker.ReferencesIn(later);
                var earlierRefs = CitationSupportChecker.ReferencesIn(earlier);
                if (refs.Count == 0 || !refs.ToHashSet().SetEquals(earlierRefs)) continue;
                var earlierFigures = AnyNumber.Matches(Marker.Replace(earlier, "")).Select(m => m.Value).ToHashSet();
                if (AnyNumber.Matches(Marker.Replace(later, "")).Any(m => !earlierFigures.Contains(m.Value))) continue; // a new figure is a new finding
                if (RetoldSources(later, new[] { (earlier, earlierRefs) }).Count > 0 || LongestSharedRun(earlier, later) >= RepeatedRunWords)
                    return $"{part}: \"{later.Trim()}\" says again what the sentence before it says for the same {(refs.Count == 1 ? "source" : "sources")} (\"{earlier.Trim()}\"). " +
                           "Say the finding once: give what the second sentence adds, or leave it out.";
            }
        }
        return null;
    }

    /// <summary>The length, in words, of the longest run of words two sentences share, markers left out.</summary>
    private static int LongestSharedRun(string a, string b)
    {
        static string[] Words(string s) => Regex.Matches(Marker.Replace(s, " ").ToLowerInvariant(), @"[\p{L}\d]+").Select(m => m.Value).ToArray();
        var x = Words(a);
        var y = Words(b);
        int best = 0;
        var run = new int[y.Length + 1];
        for (int i = 1; i <= x.Length; i++)
            for (int j = y.Length; j >= 1; j--)
            {
                run[j] = x[i - 1] == y[j - 1] ? run[j - 1] + 1 : 0;
                best = Math.Max(best, run[j]);
            }
        return best;
    }

    // "reported by [5]", "described in one study [3]": who reported it, before the marker.
    private static readonly Regex ByWhom = new(
        @"\s+(?:by|in)\s+(?:(?:one|a|another|the|two|three|several)\s+)?(?:(?:other\s+)?(?:studies|study|sources?|papers?|reviews?)\s*)?(?=\[\s*\d)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// <see cref="EmptyReportedProblem"/>, widened to a sentence that only says who reported what (issue #946):
    /// "Real-tool risk profiles are reported by [5], and test coverage improvements are reported by [3]" names no finding,
    /// and uses its markers as nouns. A sentence with a figure, or a clause that says what was found, still passes.
    /// Public for unit tests.
    /// </summary>
    public static string? EmptyReportedByProblem(string? text, string part)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            if (EmptyReportedProblem(ByWhom.Replace(sentence, " "), part) != null)
                return $"{part}: \"{sentence.Trim()}\" says only that something is reported or described, or who reported it. Say what each source found or what it means, with the finding and its figures, or leave the sentence out.";
        return null;
    }
}
