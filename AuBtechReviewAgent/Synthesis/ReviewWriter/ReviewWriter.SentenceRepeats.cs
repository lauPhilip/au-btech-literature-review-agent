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
//
// A plural that one citation closes, as in "reviews of autonomous SOCs [5]", rests the plural on one source: the noun
// (studies, papers, reviews, articles) and up to four words after it with no punctuation reach a marker of one
// reference that no other marker follows in the sentence: a plural that goes on through a list, one marker per item
// ("studies addressing routing [11], covering tours [27], and heuristics [28]", Tasarsu run 368c1e4c), is fine. An
// example ("studies such as [4]", "including", "for example"), a part of the plural ("one of the studies [4]", "among
// the reviews") and a count before a comma ("Of the 12 studies, one reports X [4]") are not plurals on one source, and
// neither is a kind of study one paper can hold several of ("two user studies [4]", "case studies", "code reviews").
// Also a soft send-back in the theme subsections (issue #1167).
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

    private static readonly Regex PluralClosedByOne = new(
        @"(?<!\b(?:case|user|field|pilot|lab|laboratory|usability|simulation|ablation|feasibility|code|peer|design|customer|online|product)\s)\b(?<noun>studies|papers|reviews|articles)\b(?<gap>(?:\s+[\p{L}\d’'-]+){0,4}?)\s*\[\d+\](?!\s*\[)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ExampleOrPart = new(
        @"\b(?:such|like|including|e\.?g|example|instance|notably|especially|particularly)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PartBefore = new(@"\b(?:one|each|any|either|neither|none)\s+of\s+(?:the\s+|these\s+|those\s+)?(?:[\p{L}-]+\s+)?$|\bamong\s+(?:the\s+)?(?:[\p{L}-]+\s+)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? PluralOnOneSourceProblem(string? text, string part)
    {
        foreach (string sentence in CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()))
        {
            string plain = Quoted.Replace(sentence, "\"\"");
            foreach (Match m in PluralClosedByOne.Matches(plain))
            {
                if (ExampleOrPart.IsMatch(m.Groups["gap"].Value) || PartBefore.IsMatch(plain[..m.Index]) || AnyMarker.IsMatch(plain[(m.Index + m.Length)..])) continue;
                return $"{part}: \"{sentence}\" speaks of several {m.Groups["noun"].Value.ToLowerInvariant()} but cites one source. Cite each source the plural covers, or name the one source in the singular.";
            }
        }
        return null;
    }
}
