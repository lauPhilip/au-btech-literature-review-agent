using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A discussion sentence that only restates the size of the evidence base or a certainty level (issue #1334). In the
// Kozak benchmark run 233c16bb the general interpretation ended on "The certainty of the evidence behind both answers is
// high. The evidence base comprises 5 studies.", and the limitations of the evidence opened on the same count in words
// in the next line. The count is the review's own and is said where the code and the limitations say it; the certainty
// is printed with each answer and in the certainty table. So an uncited sentence that says nothing but "the evidence
// base comprises N studies", "N studies were included" or "the certainty of the evidence (behind ...) is <level>" adds
// nothing to the discussion and is left out in code, with a note; it cites nothing, so no reference is lost. A
// peer-review revision of the discussion that adds one is refused. A sentence that says more, such as why the
// certainty is what it is, does not match and is kept. BareRestatement is public for unit tests.
public static partial class ReviewWriter
{
    private const string CountWord = @"(?:\d+|" + NumberWordPattern + @")";

    private static readonly Regex BareRestatementPattern = new(
        @"^(?:(?:overall|in\s+total|in\s+sum|altogether|in\s+all),\s+)?(?:" +
        // "The evidence base comprises 5 studies." / "This review rests on five studies."
        @"(?:the|this)\s+(?:evidence(?:\s+base)?|body\s+of\s+evidence|review|synthesis)\s+(?:comprises|consists\s+of|includes|included|contains|rests\s+on|draws\s+on|is\s+based\s+on|covers)\s+(?:only\s+)?" +
        CountWord + @"\s+(?:included\s+|primary\s+|empirical\s+)?(?:studies|study|sources|source|papers|paper)" +
        // "Five studies were included (in this review)."
        @"|(?:only\s+)?" + CountWord + @"\s+(?:studies|sources|papers)\s+(?:were|are)\s+included(?:\s+in\s+(?:this|the)\s+(?:review|synthesis))?" +
        // "The certainty of the evidence behind both answers is high."
        @"|the\s+(?:overall\s+)?certainty\s+of\s+(?:the\s+)?evidence(?:\s+(?:behind|for|supporting|underlying|on)\s+[^,;:()\[\]]{1,80}?)?\s+(?:is|was|remains)\s+(?:rated\s+(?:as\s+)?)?(?:high|moderate|low|very\s+low)" +
        @")\s*\.?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool BareRestatement(string sentence)
    {
        string s = (sentence ?? "").Trim();
        return s.Length > 0 && ThematicSynthesis.CitedIn(s).Count == 0 && BareRestatementPattern.IsMatch(s);
    }

    public static string DropBareRestatements(string? text, string part, List<string> notes) =>
        WithoutSentences(text, BareRestatement, s =>
            notes.Add($"In {part}, a sentence that only restated the size of the evidence base or a certainty level, which the paper states where the code writes it, was left out in code; it carried no citation, so no reference was lost: \"{s.Trim()}\""),
            (_, next) => notes.Add(OrphanNote(part, next)));

    public static string? AddedBareRestatement(string before, string after) =>
        CitationSupportChecker.SplitSentences(after ?? "").Select(s => s.Trim())
            .FirstOrDefault(s => BareRestatement(s) && !(before ?? "").Contains(s, System.StringComparison.Ordinal)) is { } added
            ? $"it adds \"{added}\", which only restates the size of the evidence base or a certainty level that the paper states elsewhere"
            : null;
}
