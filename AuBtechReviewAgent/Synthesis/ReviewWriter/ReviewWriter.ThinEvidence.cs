using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Claims a synthesis on one study cannot carry (issue #967). In run b0ead76c the themes rested on one simulation study,
// and the discussion still wrote "adaptive planning is essential for fault tolerance", with no citation, and "This
// demonstrates that ..." about that one study. When the themes rest on at least one and at most ThinEvidenceMaxStudies
// studies, the discussion is told so and code sends back a sentence with a word that claims more than one study shows.
// The rule and the check apply only then, so a review on more studies gets the same prompt and checks as before.
//
// The words are those that state a claim as settled or general ("essential", "demonstrates", "proves", "shows that"),
// as whole words, so "demonstrator" or "vitality" do not count, and a claim of a statistical result ("significantly",
// "statistically significant", "a significant improvement") unless a verified finding reports a significance test
// ("significant", a p-value or a confidence interval). "A significant gap" or "a significant part" is ordinary English.
// Quoted text, a negated word ("does not prove") and a word about a table or figure ("Figure 2 shows that") do not
// count. After the last try an uncited sentence that still overclaims is dropped, since it is the review's own reading
// and no reference is lost; a cited one is kept with a note. The checks are public for unit tests.
public static partial class ReviewWriter
{
    public const int ThinEvidenceMaxStudies = 1;

    private static readonly Regex OverclaimWords = new(
        @"\b(?:essential(?:ly)?|indispensable|crucial(?:ly)?|vital(?:ly)?|paramount|imperative|" +
        @"demonstrat(?:e|es|ed|ing)|prov(?:e|es|ed|en|ing)|establish(?:es|ed)?\s+that|show(?:s|ed|n)?\s+that|confirm(?:s|ed)?\s+that|" +
        @"conclusive(?:ly)?|definitive(?:ly)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex SignificanceWords = new(
        @"\b(?:significantly|statistically\s+significant|significant\s+(?:improvements?|reductions?|increases?|decreases?|differences?|effects?|gains?|outperformance|advantages?|associations?|correlations?))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex ReportedTest = new(
        @"significan|\bp\s*[<=≤]\s*0?[.,]\d|\bp-values?\b|confidence\s+intervals?|\b9[05]\s*%\s*CI\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static int ThemedStudies(ReviewEvidence evidence) => evidence.Themes.SelectMany(t => t.Sources).Distinct().Count();

    public static bool IsThinEvidence(ReviewEvidence evidence) => ThemedStudies(evidence) is > 0 and <= ThinEvidenceMaxStudies;

    public static bool ReportsSignificanceTest(ReviewEvidence evidence) =>
        evidence.Sources.SelectMany(s => s.Findings).Any(f => ReportedTest.IsMatch(f.Value) || ReportedTest.IsMatch(f.Quote));

    public static string ThinEvidenceRule(ReviewEvidence evidence, WritingProfile profile) => !IsThinEvidence(evidence) ? ""
        : $" The themes rest on one {profile.Source} only, so no claim may be stronger than one {profile.Source} can carry: write what that {profile.Source} found and what it may suggest, " +
          "and never use \"essential\", \"crucial\", \"vital\", \"indispensable\", \"demonstrates\", \"proves\", \"shows that\" or \"confirms that\", nor \"significantly\" unless the results report a significance test. " +
          "The review's own reading is hedged (\"may\", \"suggests\") and is never stated as a general rule. Code sends back a sentence that breaks this.";

    public static string? ThinOverclaimWord(string sentence, bool testReported)
    {
        if (ClaimVerb(sentence, OverclaimWords) is { } word) return word;
        return testReported ? null : ClaimVerb(sentence, SignificanceWords);
    }

    public static string? ThinOverclaimProblem(string? text, ReviewEvidence evidence, string part)
    {
        if (!IsThinEvidence(evidence)) return null;
        bool test = ReportsSignificanceTest(evidence);
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            if (ThinOverclaimWord(sentence, test) is { } word)
                return $"{part}: \"{sentence.Trim()}\" says \"{word}\", but the themes rest on one study only, which cannot carry that claim. " +
                       (ThematicSynthesis.CitedIn(sentence).Count == 0
                           ? "As the review's own reading, hedge it (\"may\", \"suggests\") or leave it out."
                           : "Say what the study found, with its own words and figures, and hedge what it may mean (\"suggests\", \"may\").");
        return null;
    }

    public static string DropThinOverclaims(string? text, ReviewEvidence evidence, string part, List<string> notes)
    {
        if (!IsThinEvidence(evidence)) return text ?? "";
        bool test = ReportsSignificanceTest(evidence);
        foreach (var cited in CitationSupportChecker.SplitSentences(text ?? "").Where(s => ThematicSynthesis.CitedIn(s).Count > 0))
            if (ThinOverclaimWord(cited, test) is { } word)
                notes.Add($"In {part}, a cited sentence was kept although it says \"{word}\" on a synthesis of one study: \"{cited.Trim()}\"");
        return WithoutSentences(text, s => ThematicSynthesis.CitedIn(s).Count == 0 && ThinOverclaimWord(s, test) != null,
            s => notes.Add($"In {part}, an uncited sentence that still claimed more than one study carries (\"{ThinOverclaimWord(s, test)}\") was dropped in code; it carried no citation, so no reference was lost: \"{s.Trim()}\""),
            (_, next) => notes.Add(OrphanNote(part, next)));
    }
}
