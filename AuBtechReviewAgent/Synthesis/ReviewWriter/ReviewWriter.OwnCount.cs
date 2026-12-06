// The review's own counts take no citation (#116). A sentence that states how many sources the review rests on, read in
// full or found not empirical is the review's statement, not a source's. OwnCountCited (public for unit tests) finds the
// first cited sentence that uses a number from the review's own facts as a count of sources ("13 studies", "four studies",
// "9 were read in full text"), unless a cited sentence of the results already uses that number, which makes it a number
// from the literature, or the sentence names one study with one marker ("one study ... found [n]", #962).
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

public static partial class ReviewWriter
{
    public const string OwnCountRule =
        "A sentence that states this review's own counts (how many sources it rests on, how many were read in full text, how many are not empirical) is the review's statement, not a source's: it takes no citation.";

    private static readonly Regex OwnCount = new(
        @"\b(\d+|" + NumberWordPattern + @")\s+(?:(?:included|empirical|non-empirical|primary)\s+)?(?:studies|study|records|papers|sources)\b|\b(\d+|" + NumberWordPattern + @")\s+(?:of\s+(?:them|which)\s+)?(?:were|was|are|is)\s+(?:read|assessed|appraised|included|not\s+empirical|non-empirical)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? OwnCountCited(string text, string ownFacts, string results = "")
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(ownFacts)) return null;
        var own = NumbersIn(ownFacts);
        var fromLiterature = CitationSupportChecker.SplitSentences(results)
            .Where(s => ThematicSynthesis.CitedIn(s).Count > 0).SelectMany(NumbersIn).ToHashSet();
        foreach (var sentence in CitationSupportChecker.SplitSentences(text))
        {
            if (ThematicSynthesis.CitedIn(sentence).Count == 0) continue;
            bool oneCited = ThematicSynthesis.CitedIn(sentence).Distinct().Count() == 1;
            foreach (Match m in OwnCount.Matches(Regex.Replace(sentence, @"\[[^\]]*\]", "")))
            {
                string number = AsDigits(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
                if (own.Contains(number) && !fromLiterature.Contains(number) && !(number == "1" && oneCited)) return sentence;
            }
        }
        return null;
    }
}
