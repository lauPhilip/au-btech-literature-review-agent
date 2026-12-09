using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A discussion sentence that only restates the size of the evidence base or a certainty level (issue #1334). In the
// Kozak benchmark run 233c16bb the general interpretation ended on "The certainty of the evidence behind both answers is
// high. The evidence base comprises 5 studies.", and the limitations of the evidence opened on the same count in words.
// The Razaq run eba2ba51 said "The evidence base comprises 12 sources, of which 2 are not empirical." twice in one
// paragraph, after "The certainty behind each of the four answers is rated low." although one was rated very low. The
// count is the review's own and is said where the code and the limitations say it; the certainty is printed with each
// answer and in the certainty table. So an uncited sentence that says nothing but "the evidence base comprises N
// studies", optionally ", of which M are ..." with no further clause, "N studies were included" or "the certainty (of
// the evidence) (behind ...) is <level>" adds nothing to the discussion and is left out in code, with a note; it cites
// nothing, so no reference is lost. A peer-review revision of the discussion that adds one is refused. A sentence that
// says more, such as why the certainty is what it is, does not match and is kept. So is a sentence made only of such
// certainty clauses joined by commas, "and" or semicolons, with "the answer to RQ1 rests on (is of) low certainty" and
// the elliptic "the answer to RQ3 on moderate certainty" as clauses, and "The certainty of the evidence varies across
// the research questions." (issue #1499; Kozak run 4cbfe991 and Razaq run 3d91b732 ended their interpretation on the
// levels the answers, the table and the conclusion give). BareRestatement is public for tests.
public static partial class ReviewWriter
{
    private const string CountWord = @"(?:\d+|" + NumberWordPattern + @")";

    private static readonly Regex BareRestatementPattern = new(
        @"^(?:(?:overall|in\s+total|in\s+sum|altogether|in\s+all),\s+)?(?:" +
        @"(?:the|this)\s+(?:evidence(?:\s+base)?|body\s+of\s+evidence|review|synthesis)\s+(?:comprises|consists\s+of|includes|included|contains|rests\s+on|draws\s+on|is\s+based\s+on|covers)\s+(?:only\s+)?" +
        CountWord + @"\s+(?:included\s+|primary\s+|empirical\s+)?(?:studies|study|sources|source|papers|paper)" +
        @"(?:,\s+of\s+which\s+" + CountWord + @"\s+(?:is|are|was|were)\s+[^,;:.()\[\]]{1,60})?" +
        @"|(?:only\s+)?" + CountWord + @"\s+(?:studies|sources|papers)\s+(?:were|are)\s+included(?:\s+in\s+(?:this|the)\s+(?:review|synthesis))?" +
        @"|the\s+(?:overall\s+)?certainty(?:\s+of\s+(?:the\s+)?evidence)?(?:\s+(?:behind|for|supporting|underlying|on)\s+[^,;:()\[\]]{1,80}?)?\s+(?:is|was|remains)\s+(?:rated\s+(?:as\s+)?)?(?:high|moderate|low|very\s+low)" +
        @")\s*\.?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const string CertaintyLevelWord = @"(?:high|moderate|low|very\s+low)";

    private static readonly Regex CertaintyClause = new(
        @"^(?:the\s+(?:overall\s+)?certainty(?:\s+of\s+(?:the\s+)?evidence)?(?:\s+(?:behind|for|supporting|underlying|on)\s+[^,;:()\[\]]{1,80}?)?\s+(?:is|was|remains)\s+(?:rated\s+(?:as\s+)?)?" + CertaintyLevelWord +
        @"|(?:the\s+)?answer\s+to\s+(?:RQ\s*\d+|the\s+\w+\s+(?:research\s+)?question)\s+(?:(?:rests|rested)\s+on\s+|is\s+of\s+|has\s+|on\s+)" + CertaintyLevelWord + @"\s+certainty(?:\s+evidence)?)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CertaintyVaries = new(
        @"^the\s+certainty(?:\s+of\s+(?:the\s+)?evidence)?\s+(?:varies|differs|ranges)\s+(?:across|between|among|by)\s+(?:the\s+)?(?:research\s+)?(?:questions|answers)\s*\.?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CertaintyClauseBreak = new(@"\s*(?:;|,?\s+and\s+|,)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static bool CertaintyLevelsOnly(string s)
    {
        if (CertaintyVaries.IsMatch(s)) return true;
        var clauses = CertaintyClauseBreak.Split(s.TrimEnd('.', ' ')).Where(c => c.Length > 0).ToList();
        return clauses.Count > 1 && clauses.All(c => CertaintyClause.IsMatch(c.Trim()));
    }

    public static bool BareRestatement(string sentence)
    {
        string s = (sentence ?? "").Trim();
        return s.Length > 0 && ThematicSynthesis.CitedIn(s).Count == 0 && (BareRestatementPattern.IsMatch(s) || CertaintyLevelsOnly(s));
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
