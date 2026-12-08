using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Repeats inside one sentence (issue #1167). The Kozak rerun 6f5b2587 cited the same study in two markers of one
// sentence, and the El-Attar rerun 983144f1 said "insufficient automation" twice in one sentence. A sentence cites a
// source twice when one reference number is in two of its markers, ranges counted; it says a phrase twice when two
// words in a row, each of at least PhraseWordLetters letters, come again later in the sentence, markers and quotes left
// out. Both are soft send-backs in the theme subsections. The checks are public for unit tests.
public static partial class ReviewWriter
{
    public const int PhraseWordLetters = 5;

    private static readonly Regex AnyMarker = new(@"\[[^\]]*\]", RegexOptions.Compiled);
    private static readonly Regex Quoted = new("[\"“][^\"”]*[\"”]", RegexOptions.Compiled);

    public static string? SameSourceTwiceProblem(string? text, string part)
    {
        foreach (string sentence in CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()))
        {
            var seen = new HashSet<int>();
            foreach (Match marker in AnyMarker.Matches(sentence))
                foreach (int reference in CitationSupportChecker.ReferencesIn(marker.Value).Distinct())
                    if (!seen.Add(reference))
                        return $"{part}: \"{sentence}\" cites [{reference}] twice. Cite a source once in a sentence: put its marker after the last claim it backs, or give the second claim its own sentence.";
        }
        return null;
    }

    public static string? RepeatedPhraseProblem(string? text, string part)
    {
        foreach (string sentence in CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()))
        {
            var words = Regex.Matches(Quoted.Replace(AnyMarker.Replace(sentence, " "), " ").ToLowerInvariant(), @"[\p{L}\d-]+").Select(m => m.Value).ToList();
            var pairs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < words.Count; i++)
            {
                if (words[i].Length < PhraseWordLetters || words[i + 1].Length < PhraseWordLetters) continue;
                string pair = words[i] + " " + words[i + 1];
                if (!pairs.Add(pair))
                    return $"{part}: \"{sentence}\" says \"{pair}\" twice. Say it once, or refer back to it (\"it\", \"this\").";
            }
        }
        return null;
    }
}
