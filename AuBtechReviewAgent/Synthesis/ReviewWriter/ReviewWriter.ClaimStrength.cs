using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The strength of a claim matches its certainty and its study design (issue #847). The words carry it: "shows",
// "demonstrates", "proves", "establishes" and "causes" claim more than "suggests" or "is associated with". This file is
// the certainty half: an answer or conclusion sentence whose answer is rated low or very low may use none of
// StrongVerbs (those five in all their forms), and one rated moderate may not say "prove" or "establish". The lists are
// short on purpose, whole words only, so a reader can see exactly what is sent back. A verb about a table or a figure
// ("the table shows", "Figure 2 shows", "as shown below") describes the paper, not the evidence; a negated verb ("does
// not prove", "cannot establish", "no study showed") claims nothing; the noun ("the causes of failure", "a likely
// cause") is not the verb; and quoted passages are blanked out, so a verb a source's words use is not the review's.
// Each answer is held to the rating of its own question, and the conclusion, which reads all the answers together, to
// the weakest rating. The prompt rule is left out when no answer is rated; it ends with CertaintyReasonRule (#1151). The design half is in DesignClaimProblem.
public static partial class ReviewWriter
{
    private static readonly Regex StrongVerbs = new(
        @"\b(?:show(?:s|ed|n)?|demonstrat(?:e|es|ed|ing)|prov(?:e|es|ed|en|ing)|establish(?:es|ed|ing)?|caus(?:es|ed|ing))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex ProofVerbs = new(@"\b(?:prov(?:e|es|ed|en|ing)|establish(?:es|ed|ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex QuotedText = new("\"[^\"]*\"|“[^”]*”", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex AboutThePaperBefore = new(
        @"\b(?:tables?|figures?|fig|panel|chart|graph|map|diagram|appendix|box|above|below)\.?(?:\s+\w?\d+\w?)?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex AboutThePaperAfter = new(@"^\s+(?:in|below|above|here)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex Negation = new(@"\b(?:not|no|never|nor|cannot|without|hardly|barely)\b|n't\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex NegationClauseBreak = new(@"[,;:]|\b(?:but|however|although|though|whereas|while|yet)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex NounBefore = new(
        @"\b(?:the|a|an|these|those|this|that|its|their|main|root|likely|possible|probable|common|other|underlying|several|many|two|three|of)\s+$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex OfAfter = new(@"^\s+of\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string WithoutQuotes(string text) => QuotedText.Replace(text, m => new string(' ', m.Length));

    private static bool IsNegated(string before)
    {
        var clause = NegationClauseBreak.Split(before)[^1];
        var lastWords = clause.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(4);
        return Negation.IsMatch(string.Join(' ', lastWords));
    }

    private static string? ClaimVerb(string sentence, Regex rule)
    {
        string text = WithoutQuotes(sentence);
        foreach (Match m in rule.Matches(text))
        {
            string before = text[..m.Index], after = text[(m.Index + m.Length)..];
            if (AboutThePaperBefore.IsMatch(before) || AboutThePaperAfter.IsMatch(after) || IsNegated(before)) continue;
            if (m.Value.StartsWith("caus", StringComparison.OrdinalIgnoreCase) && (NounBefore.IsMatch(before) || OfAfter.IsMatch(after))) continue;
            return m.Value;
        }
        return null;
    }

    public static string? StrongVerbUnder(string sentence, string? level) => level?.Trim().ToLowerInvariant() switch
    {
        "low" or "very low" => ClaimVerb(sentence, StrongVerbs),
        "moderate" => ClaimVerb(sentence, ProofVerbs),
        _ => null,
    };

    public static IReadOnlyList<(string Sentence, string Verb)> StrongVerbSentences(string? text, string? level) =>
        CitationSupportChecker.SplitSentences(text ?? "").Select(s => (Sentence: s, Verb: StrongVerbUnder(s, level)))
            .Where(x => x.Verb != null).Select(x => (x.Sentence, x.Verb!)).ToList();

    public static string? LowestLevel(IReadOnlyList<AnswerCertainty>? certainty)
    {
        static int Rank(string? l) => l?.Trim().ToLowerInvariant() switch { "very low" => 1, "low" => 2, "moderate" => 3, "high" => 4, _ => 0 };
        return certainty?.Where(c => Rank(c.Level) > 0).OrderBy(c => Rank(c.Level)).Select(c => c.Level).FirstOrDefault();
    }

    public static string? LevelOf(IReadOnlyList<AnswerCertainty>? certainty, string questionId) =>
        certainty?.FirstOrDefault(c => string.Equals(c.Question, questionId, StringComparison.OrdinalIgnoreCase))?.Level;

    public static string? StrongVerbProblem(string? text, string? level, string part) =>
        StrongVerbSentences(text, level).FirstOrDefault() is { Verb: not null } first
            ? $"{part}: \"{first.Sentence.Trim()}\" says \"{first.Verb}\", but the evidence behind it is rated {level!.Trim()} certainty. " +
              (level.Trim().Equals("moderate", StringComparison.OrdinalIgnoreCase) ? "Moderate certainty does not allow \"prove\" or \"establish\"; " : "Low certainty does not allow \"show\", \"demonstrate\", \"prove\", \"establish\" or \"cause\"; ") +
              "write \"suggest\", \"is associated with\" or \"may\" instead."
            : null;

    public static string? AnswerStrengthProblem(IReadOnlyList<string>? answers, IReadOnlyList<string> ids, IReadOnlyList<AnswerCertainty>? certainty)
    {
        for (int i = 0; answers != null && i < answers.Count && i < ids.Count; i++)
            if (StrongVerbProblem(answers[i], LevelOf(certainty, ids[i]), $"answer to {ids[i]}") is { } problem) return problem;
        return null;
    }

    public static string ClaimStrengthRule(IReadOnlyList<AnswerCertainty>? certainty, string part) =>
        certainty == null || !certainty.Any(c => c.Level != null) ? ""
            : $" Where {part} rests on an answer rated low or very low certainty, it uses none of \"show\", \"demonstrate\", \"prove\", \"establish\" or \"cause\"; where the rating is moderate, it does not say \"prove\" or \"establish\". Code sends back a sentence that does, once." + CertaintyReasonRule;
}
