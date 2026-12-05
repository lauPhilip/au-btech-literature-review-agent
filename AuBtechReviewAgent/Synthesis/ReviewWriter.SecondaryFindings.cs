using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// A finding taken from a secondary study is what that review found across the studies it read, not a finding of its own
/// (issue #988). Run 63e454a5's theme on safety mechanisms said "HIL-integrated agentic test pipelines exhibit 15–25
/// percentage point better fault coverage [devgan2025agentic]", the pooled figure of a systematic review of 25 primary
/// sources, as if one study had measured it. The theme writer is told which sources are reviews, and a sentence that
/// cites only reviews without saying so is sent back once.
/// </summary>
public static partial class ReviewWriter
{
    // Words that say a finding comes from a review of other studies: "a systematic review reports", "across the 25 studies
    // it reviewed", "a meta-analysis pooled", "the survey found". Read anywhere in the sentence that cites the review.
    private static readonly Regex ReviewWord = new(
        @"\b(?:reviews?|reviewed|reviewing|meta[\s-]?analys[ie]s|meta[\s-]?analytic|surveys?|surveyed|mapping|pooled|synthes(?:is|es|i[sz]ed|i[sz]ing)|tertiary|umbrella|" +
        @"(?:primary|reviewed|included|other|earlier|prior) (?:studies|sources|papers|work)|across (?:\d+|the|several|many|\w+teen|\w+ty(?:-\w+)?) (?:\w+ )?(?:studies|sources|papers))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>Whether a sentence names its finding as a review's (<see cref="ReviewWord"/>). Public for unit tests.</summary>
    public static bool SaysItIsAReview(string sentence) => ReviewWord.IsMatch(WithoutQuotes(sentence));

    /// <summary>
    /// The first sentence that cites only secondary studies and does not say its finding is what a review found, as a
    /// message, or null (issue #988). A sentence that also cites a primary study is not judged: the claim is then backed by
    /// that study's own evidence as well. Empty <paramref name="secondary"/> never finds anything.
    /// </summary>
    public static string? SecondaryFindingProblem(string? text, IReadOnlyDictionary<int, string> secondary, string part)
    {
        if (secondary.Count == 0) return null;
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            var refs = CitationSupportChecker.ReferencesIn(sentence).Distinct().ToList();
            if (refs.Count == 0 || !refs.All(secondary.ContainsKey) || SaysItIsAReview(sentence)) continue;
            string named = string.Join(" and ", refs.Select(r => $"{SecondaryArticle(secondary[r])} {secondary[r]} [{r}]"));
            return $"{part}: \"{sentence.Trim()}\" cites only {named}, a review of other studies, but reports the finding as if one study had found it. " +
                   $"Say that the review found it, across the studies it covers (\"{SecondaryArticle(secondary[refs[0]])} {secondary[refs[0]]} of earlier studies reports X [{refs[0]}]\").";
        }
        return null;
    }

    /// <summary>
    /// The prompt rule that reports a secondary study's findings as the review's (issue #988); empty when the evidence has
    /// no secondary study, so the prompt is as before. Only the reviews among <paramref name="sources"/> are named.
    /// </summary>
    public static string SecondaryFindingRule(ReviewEvidence evidence, IEnumerable<int> sources)
    {
        var here = sources.Distinct().Where(evidence.SecondaryStudies.ContainsKey).OrderBy(r => r).ToList();
        if (here.Count == 0) return "";
        bool one = here.Count == 1;
        string list = string.Join(", ", here.Select(r => $"[{r}] ({evidence.SecondaryStudies[r]})"));
        return $"{list} {(one ? "is a review" : "are reviews")} of other studies: report {(one ? "its" : "their")} findings as what the review found across the studies it covers " +
               "(\"a systematic review of 25 studies reports X [n]\"), never as a finding of its own. Code sends back once a sentence that cites only a review and does not say so.";
    }

    private static string SecondaryArticle(string kind) => kind.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(kind[0])) ? "an" : "a";
}
