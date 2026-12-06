using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Wording checks on model text (issues #746 and #747, run 866a897b): a sentence that opens on a numeral, a sentence
// whose only claim is that something "is reported", another theme named with its title case in running text, and a
// cited sentence that says what this review read its sources from. Each returns a message that sends the text back, or
// null. The numeral, the empty-sentence and the theme-name checks are soft in the writers, so no text is lost to them.
//
// The numeral check splits the text itself, because CitationSupportChecker.SplitSentences does not start a sentence on
// a digit; a full stop after an abbreviation ("et al. 2020", "Fig. 3") does not end a sentence. A sentence says only
// that something exists when each of its clauses, without markers, ends on "is reported" or "is described"; a figure is
// a finding, however it is worded. Inside a sentence a theme name is written in lower case, keeping acronyms and names
// with digits; a name that is already lower case, has no capital to lower, or opens the sentence is not checked.
// Whether a source was read from its abstract or in full is in the review's ledger, not in the source, so a cited
// sentence that mentions "abstract-only" or "full text" makes the source look as if it said so; ReadingBasisSentence
// covers the uncited ones. Uncited sentences that only say what this review read its sources from are dropped (issue
// #802): the limitations the code writes say that once, and a model that kept repeating it cost run eff15419 its whole
// closing. Each dropped sentence is written to the notes, and one that leaves the next sentence pointing back to it is
// passed on as an orphan (issue #947). The checks are public for unit tests.
public static partial class ReviewWriter
{
    public const string NumeralOpeningRule = "Never open a sentence with a numeral: spell the number out or reword (\"Of the 16 studies, 12 ...\").";

    public static string WordingRule(WritingProfile profile) =>
        $"Never open a sentence with a numeral: spell the number out or reword (\"Of the 16 {profile.Sources}, 12 ...\"). " +
        $"Every sentence says what a {profile.Source} found or means; never write a sentence whose only verb is \"is reported\" or \"is described\" (\"X is reported [1], and Y is reported [2].\"), since that says only that something exists. " +
        $"When a sentence uses a term it takes from a {profile.Source} (a name for a part, a step or a mechanism), it says in a few words what the term means; when that takes too long, it leaves the detail out. " +
        "When you refer to another theme, write its name in lower case, keeping acronyms (\"as reported under architectural and agent-level safety mechanisms\"), never with its capitals. " + StockPhraseRule;

    public static string ProcessFactsRule(WritingProfile profile) =>
        $"A sentence that cites a {profile.Source} says only what that {profile.Source} states. Facts about how this review was done, such as whether a {profile.Source} was read from its abstract only or in full text, are not in any {profile.Source}; the methods text reports them, so leave them out of every cited sentence.";

    public static string ThemeNameInText(string? name) =>
        string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => ArticleKeywords.KeepsCapitals(w) ? w : w.ToLowerInvariant()));

    private static readonly Regex Abbreviation = new(@"(?:^|\s)(?:al|fig|figs|no|nos|eq|eqs|vs|approx|ca|cf|p|pp|vol|sec|ch)\.$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string? NumeralOpeningProblem(string? text, string part)
    {
        var pieces = Regex.Split((text ?? "").Trim(), @"(?<=[.!?])\s+|\n+").Where(p => p.Length > 0).ToList();
        for (int i = 0; i < pieces.Count; i++)
            if (char.IsDigit(pieces[i][0]) && (i == 0 || !Abbreviation.IsMatch(pieces[i - 1])))
                return $"{part}: \"{pieces[i]}\" opens on a numeral; spell the number out or reword the sentence.";
        return null;
    }

    private static readonly Regex Marker = new(@"\s*\[[^\]]*\]", RegexOptions.Compiled);
    private static readonly Regex ClauseBreak = new(@"\s*(?:;|,\s*(?:and|while|but)\b)\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex OnlyReported = new(@"^\S+(?:\s+\S+)*\s+(?:is|are|was|were)\s+(?:also\s+)?(?:reported|described)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string? EmptyReportedProblem(string? text, string part)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            string bare = Marker.Replace(sentence, "").Trim().TrimEnd('.', '!', '?', ' ');
            if (bare.Any(char.IsDigit)) continue;
            var clauses = ClauseBreak.Split(bare).Where(c => c.Length > 0).ToList();
            if (clauses.Count > 0 && clauses.All(c => OnlyReported.IsMatch(c.Trim().TrimEnd(','))))
                return $"{part}: \"{sentence}\" says only that something is reported or described. Say what it found or what it means, with the finding, or leave the sentence out.";
        }
        return null;
    }

    public static string? OtherThemeCaseProblem(string? text, IEnumerable<string> otherThemeNames)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            foreach (var name in otherThemeNames.Where(n => !string.IsNullOrWhiteSpace(n)))
                if (ThemeNameInText(name) != name.Trim() && sentence.Length > 1 && sentence.IndexOf(name.Trim(), 1, StringComparison.Ordinal) > 0)
                    return $"\"{sentence}\" names another theme with its capitals; write \"{ThemeNameInText(name)}\" in running text, or name the section.";
        return null;
    }

    private static readonly Regex ReadingBasisWords = new(
        @"\babstracts?[- ]only\b|\bfull[- ]?texts?\b|\bonly\s+(?:the\s+|their\s+|its\s+)?abstracts?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? CitedReadingBasisProblem(string? text, string part) =>
        CitationSupportChecker.SplitSentences(text ?? "").FirstOrDefault(s => ThematicSynthesis.CitedIn(s).Count > 0 && ReadingBasisWords.IsMatch(s)) is { } sentence
            ? $"{part}: \"{sentence}\" cites a source for what this review read it from (its abstract only or its full text). That is a fact about this review, not about the source, and the methods text reports it; leave it out of the sentence."
            : null;

    public static string DropReadingBasis(string? text, string part, List<string> notes, List<(string Dropped, string Next)>? orphans = null) =>
        WithoutSentences(text, s => ThematicSynthesis.CitedIn(s).Count == 0 && ReadingBasis.IsMatch(s),
            s => notes.Add($"In {part}, a sentence that only says what the review read its sources from was dropped in code, because the limitations written in code say that once: \"{s.Trim()}\""),
            (dropped, next) => { notes.Add(OrphanNote(part, next)); orphans?.Add((dropped, next)); }).Trim();
}
