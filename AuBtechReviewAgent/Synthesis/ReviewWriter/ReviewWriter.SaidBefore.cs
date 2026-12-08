using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A sentence said before, further back than the sentence just before it (issue #1150). The benchmark reruns of 7
// December 2026 repeated the same claim and source twice within one theme, printed two discussion sentences word for
// word twice, and copied result sentences into the discussion. RepeatedNeighbourProblem compares only neighbours in a
// paragraph, and RetoldParagraph fires only when half a paragraph retells the results. Here a later sentence of the same
// text repeats an earlier one when it adds no figure the earlier one lacks and either shares a run of VerbatimRunWords
// words with it while citing no source the earlier one does not (both uncited, or its sources among the earlier one's),
// or cites exactly the same sources and tells their finding again (RetoldSources) or shares a run of RepeatedRunWords
// words. The same words cited to other sources are a comparison, not a repeat. A discussion sentence that shares a run
// of VerbatimRunWords words with a sentence of the results, cites none of its sources' others and adds no figure,
// copies the results. Both are soft send-backs in the writers. A later sentence that cites several sources, all cited
// in one earlier sentence, and whose own words are mostly that sentence's (RetoldMinShared words and RetoldShare of them),
// sums the earlier one up for some of its sources and repeats it too: "The studies point to scarce corpora [2] and
// limited search paths [3] as obstacles." after the theme's first sentence named both for [1], [2] and [3] (Razaq run
// eba2ba51, issue #1342). The checks are public for unit tests.
public static partial class ReviewWriter
{
    public const int VerbatimRunWords = 10;

    private static List<string> SentencesOf(string? text) =>
        Regex.Split((text ?? "").Trim(), @"\n\s*\n").SelectMany(p => CitationSupportChecker.SplitSentences(p)).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

    private static bool AddsAFigure(string later, string earlier)
    {
        var before = AnyNumber.Matches(Marker.Replace(earlier, "")).Select(m => m.Value).ToHashSet();
        return AnyNumber.Matches(Marker.Replace(later, "")).Any(m => !before.Contains(m.Value));
    }

    public static bool RepeatsEarlier(string later, string earlier)
    {
        if (AddsAFigure(later, earlier)) return false;
        var refs = CitationSupportChecker.ReferencesIn(later);
        var earlierRefs = CitationSupportChecker.ReferencesIn(earlier);
        bool sameSources = refs.Count == 0 ? earlierRefs.Count == 0 : refs.All(earlierRefs.Contains);
        if (sameSources && LongestSharedRun(earlier, later) >= VerbatimRunWords) return true;
        if (refs.Count >= 2 && sameSources && SumsUp(later, earlier)) return true;
        if (refs.Count == 0 || !refs.ToHashSet().SetEquals(earlierRefs)) return false;
        return RetoldSources(later, new[] { (earlier, earlierRefs) }).Count > 0 || LongestSharedRun(earlier, later) >= RepeatedRunWords;
    }

    private static bool SumsUp(string later, string earlier)
    {
        var words = FindingWords(later);
        words.Remove("studie");
        var said = FindingWords(earlier);
        int shared = words.Count(said.Contains);
        return shared >= RetoldMinShared && shared >= words.Count * RetoldShare;
    }

    public static string? SaidEarlierProblem(string? text, string part)
    {
        var sentences = SentencesOf(text);
        for (int j = 1; j < sentences.Count; j++)
            for (int i = 0; i < j; i++)
                if (RepeatsEarlier(sentences[j], sentences[i]))
                    return $"{part}: \"{sentences[j]}\" says again what an earlier sentence says (\"{sentences[i]}\"). Say each finding once: give what the later sentence adds, or leave it out.";
        return null;
    }

    public static string? CopiedResultsProblem(string? discussion, IEnumerable<string> themeTexts)
    {
        var results = themeTexts.SelectMany(SentencesOf).ToList();
        foreach (var sentence in SentencesOf(discussion))
            if (results.FirstOrDefault(r => !AddsAFigure(sentence, r) && CitationSupportChecker.ReferencesIn(sentence).All(CitationSupportChecker.ReferencesIn(r).Contains)
                    && LongestSharedRun(r, sentence) >= VerbatimRunWords) is { } copied)
                return $"the discussion: \"{sentence}\" copies a sentence of the results (\"{copied}\"). The results are printed above; say what they mean instead of repeating them.";
        return null;
    }
}
