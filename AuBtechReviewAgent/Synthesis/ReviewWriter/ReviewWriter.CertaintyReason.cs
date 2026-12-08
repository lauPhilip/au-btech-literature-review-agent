using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Model text gives no reason of its own for a certainty rating (issue #1151). Razaq 28a57554 wrote that its evidence was
// of "low certainty, reflecting quantitative nonrandomized designs", and Kozak 460d00ba that the rating "reflects ...
// varied contexts without a common comparison", while certainty.json's only downgrade was "read from abstract only".
// The reasons are recorded in code and printed beside each rating (the certainty table and the phrase under each
// answer), so a sentence that names a rating, or speaks of the rating, and then explains it ("reflecting", "because",
// "due to", "driven by", "stemming from", "given the") is sent back once with this reason, and kept with a note after.
// A sentence that only states the rating passes, and so does a reason given before the rating is named.
public static partial class ReviewWriter
{
    private static readonly Regex CertaintyRatingNamed = new(
        @"\b(?:(?:very\s+)?low|moderate|high)(?:-|\s+)certainty\b|\b(?:certainty|rating|grading)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex ReasonGiven = new(
        @"\b(?:reflect(?:s|ed|ing)?|because|due\s+to|owing\s+to|driven\s+by|stem(?:s|med|ming)?\s+from|as\s+a\s+result\s+of|attributable\s+to|on\s+account\s+of|given\s+(?:the|that|their|its))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public const string CertaintyReasonRule =
        " Give no reason of your own for a certainty rating (not \"low certainty, reflecting ...\" or \"because ...\"): code prints the recorded reasons beside each rating, and sends back a sentence that explains one.";

    public static string? CertaintyReasonSentence(string? text) =>
        CitationSupportChecker.SplitSentences(WithoutQuotes(text ?? "")).Select(s => s.Trim()).FirstOrDefault(s =>
            CertaintyRatingNamed.Match(s) is { Success: true } named && ReasonGiven.IsMatch(s, named.Index + named.Length));

    public static string? CertaintyReasonProblem(string? text, string part) =>
        CertaintyReasonSentence(text) is { } sentence
            ? $"{part}: \"{sentence}\" gives its own reason for a certainty rating. The reasons are recorded in code and printed beside each rating; state the rating without explaining it."
            : null;
}
