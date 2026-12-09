using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A finding taken from a secondary study is what that review found across the studies it read, not a finding of its own
// (issue #988). Run 63e454a5's theme on safety mechanisms said "HIL-integrated agentic test pipelines exhibit 15–25
// percentage point better fault coverage [devgan2025agentic]", the pooled figure of a systematic review of 25 primary
// sources, as if one study had measured it. The theme writer is told which sources are reviews; the rule is empty when
// the evidence has no secondary study, so the prompt is as before. A sentence that cites only reviews and does not say
// anywhere that its finding is a review's ("a systematic review reports", "across the 25 studies it reviewed", "a
// meta-analysis pooled", "the survey found") is sent back once. A sentence that also cites a primary study is not
// judged, since that study's own evidence backs the claim too. A sentence of several clauses names each review in its
// own clause or an earlier one: "An earlier systematic review [1] reports X, and [7] reports Y" cites two reviews but
// names only the first (El-Attar run 3363621a, issue #1361). The answers to the research questions are checked too, and
// sent back once (ReviewWriter.Discussion.cs). The checks are public for unit tests.
public static partial class ReviewWriter
{
    private static readonly Regex ReviewWord = new(
        @"\b(?:reviews?|reviewed|reviewing|meta[\s-]?analys[ie]s|meta[\s-]?analytic|surveys?|surveyed|mapping|pooled|synthes(?:is|es|i[sz]ed|i[sz]ing)|tertiary|umbrella|" +
        @"(?:primary|reviewed|included|other|earlier|prior) (?:studies|sources|papers|work)|across (?:\d+|the|several|many|\w+teen|\w+ty(?:-\w+)?) (?:\w+ )?(?:studies|sources|papers))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static bool SaysItIsAReview(string sentence) => ReviewWord.IsMatch(WithoutQuotes(sentence));

    public static string? SecondaryFindingProblem(string? text, IReadOnlyDictionary<int, string> secondary, string part)
    {
        if (secondary.Count == 0) return null;
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            var refs = CitationSupportChecker.ReferencesIn(sentence).Distinct().ToList();
            if (refs.Count == 0 || !refs.All(secondary.ContainsKey) || EachReviewNamed(sentence)) continue;
            refs = UnnamedReviews(sentence);
            string named = string.Join(" and ", refs.Select(r => $"{SecondaryArticle(secondary[r])} {secondary[r]} [{r}]"));
            return $"{part}: \"{sentence.Trim()}\" cites only {named}, a review of other studies, but reports the finding as if one study had found it. " +
                   $"Say that the review found it, across the studies it covers (\"{SecondaryArticle(secondary[refs[0]])} {secondary[refs[0]]} of earlier studies reports X [{refs[0]}]\").";
        }
        return null;
    }

    public static string SecondaryFindingRule(ReviewEvidence evidence, IEnumerable<int> sources)
    {
        var here = sources.Distinct().Where(evidence.SecondaryStudies.ContainsKey).OrderBy(r => r).ToList();
        if (here.Count == 0) return "";
        bool one = here.Count == 1;
        string list = string.Join(", ", here.Select(r => $"[{r}] ({evidence.SecondaryStudies[r]})"));
        return $"{list} {(one ? "is a review" : "are reviews")} of other studies: report {(one ? "its" : "their")} findings as what the review found across the studies it covers " +
               "(\"a systematic review of 25 studies reports X [n]\"), never as a finding of its own. Code sends back once a sentence that cites only a review and does not say so.";
    }

    private static readonly Regex ReviewClauseBreak = new(@";|,\s+(?:and|but|while|whereas|yet)\b|\s(?:while|whereas)\b", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static bool EachReviewNamed(string sentence) => UnnamedReviews(sentence).Count == 0;

    private static List<int> UnnamedReviews(string sentence)
    {
        var named = new HashSet<int>();
        var unnamed = new List<int>();
        bool carried = false;
        foreach (var clause in ReviewClauseBreak.Split(sentence))
        {
            var refs = CitationSupportChecker.ReferencesIn(clause).Distinct().ToList();
            if (SaysItIsAReview(clause) || carried) named.UnionWith(refs);
            else unnamed.AddRange(refs.Where(r => !named.Contains(r)));
            carried = refs.Count == 0 && (carried || SaysItIsAReview(clause));
        }
        return unnamed.Distinct().ToList();
    }

    private static string SecondaryArticle(string kind) => kind.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(kind[0])) ? "an" : "a";
}
