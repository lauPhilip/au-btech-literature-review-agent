using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Overreach that passes the per-sentence citation check (issue #1174). In the El-Attar rerun 983144f1 the results said
// the evidence "does not explain whether this reflects different evaluation criteria", and the discussion turned that
// into a finding: "The divergence is not explained by the different evaluation criteria used". Here a question the
// results leave open ("does not explain whether ...", "it is unclear why ...") is read in code, and a discussion
// sentence that settles it, by saying what something is or is not explained by, caused by, driven by or reflects, with at
// least two of its words and no hedge (may, might, could, whether, unclear), is sent back. A theme sentence that reads
// agreement or consistency into its studies ("These studies agree that ...", "a consistent benefit") is sent back too,
// as the discussion's already is (AgreementSentence). Both are soft send-backs. The checks are public for unit tests.
public static partial class ReviewWriter
{
    private static readonly Regex LeftOpen = new(
        @"\b(?:does|do|did)\s+not\s+(?:explain|show|establish|tell|say|settle)\s+(?:whether|why|if|how)\b(?<rest>[^.;]*)" +
        @"|\b(?:unclear|not\s+known|unknown|untested|an\s+open\s+question)\s+(?:whether|why|if|how)\b(?<rest>[^.;]*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Settles = new(
        @"\b(?:is|are|was|were)\s+(?:not\s+)?(?:explained|caused|driven|accounted\s+for|due)\s+(?:by|to)\b|\b(?:reflects?|stems?\s+from)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Hedged = new(@"\b(?:may|might|could|possibly|perhaps|whether|unclear|uncertain|not\s+known)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? SettledOpenQuestionProblem(string? discussion, IEnumerable<string> themeTexts)
    {
        var open = themeTexts.SelectMany(t => LeftOpen.Matches(t ?? "")).Select(m => (Text: m.Value.Trim(), Words: FindingWords(m.Groups["rest"].Value)))
            .Where(o => o.Words.Count >= 2).ToList();
        if (open.Count == 0) return null;
        foreach (var sentence in SentencesOf(discussion))
        {
            if (!Settles.IsMatch(sentence) || Hedged.IsMatch(sentence)) continue;
            var words = FindingWords(sentence);
            if (open.FirstOrDefault(o => o.Words.Count(words.Contains) >= 2) is { Text: not null } left)
                return $"the discussion: \"{sentence}\" states as settled what the results leave open (\"{left.Text}\"). Say that the evidence does not settle it, or leave the sentence out.";
        }
        return null;
    }

    public static string? ThemeAgreementProblem(string? text) =>
        AgreementSentence(text ?? "") is { } agreement
            ? $"the subsection: \"{agreement.Trim()}\" reads agreement or consistency into the studies. Say what each study measured, and claim agreement only where studies measure the same outcome and the text shows it."
            : null;
}
