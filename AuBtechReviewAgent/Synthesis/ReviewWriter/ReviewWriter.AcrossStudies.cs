using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Synthesis across studies, not one summary after another (issue #846). A theme that goes "Smith found ... Jones found
// ... Lee reported ..." is a summary: a reader of a review expects to be told where the studies agree, where they
// differ and what might explain the difference. The prompt asks for the finding across studies first, then the studies
// that support, qualify or contradict it (AcrossStudiesRule). Code finds a run of ListingRunSentences or more
// consecutive sentences that each cite exactly one study, a different one from the sentence before, quotes the first
// run and sends the theme back once, then keeps it. A sentence with two or more studies is a comparison and ends a run.
// A sentence with no citation also ends a run, on purpose: it is most often the writer's own link between findings
// ("This differs because ..."), which is what a synthesis needs, and a list rarely has one. A sentence on the same
// study as the one before ends the run and starts a new one, so a study told in two sentences is not a list. The rule
// is narrower than ListingProblem, which judges only large themes by a share of their sentences; this one judges any
// theme by a run in a row.
//
// A sentence that joins two single-study summaries with "and" or a semicolon ("Smith found a loop [1], and Jones found a
// gate [2].") is two summaries, not a comparison (issue #1185): in the Kozak rerun 460d00ba the themes merged pairs of
// summaries this way after a send-back, and the self-check passed them. Such a sentence counts as its clauses, each
// citing one study, unless it uses a word that compares (whereas, while, but, unlike, both, similarly, also, than ...).
public static partial class ReviewWriter
{
    public const int ListingRunSentences = 4;

    public static string AcrossStudiesRule(WritingProfile profile) =>
        $"Lead each paragraph with the finding across the {profile.Sources}, then give the {profile.Sources} that support it, qualify it or contradict it. " +
        $"Where {profile.Sources} disagree, name a likely reason only when the evidence above shows one (design, setting, population or year), and otherwise say that the evidence does not explain the difference. " +
        $"Do not walk through the {profile.Sources} one at a time (\"one found ... another found ... a third reported ...\"): that is a summary, not a synthesis. " +
        $"Code sends back a run of {ListingRunSentences} or more sentences that each cite one different {profile.Source}.";

    public static IReadOnlyList<IReadOnlyList<string>> OneStudyRuns(string? text)
    {
        var runs = new List<IReadOnlyList<string>>();
        var current = new List<string>();
        int? last = null;
        void End()
        {
            if (current.Count >= ListingRunSentences) runs.Add(current);
            current = new List<string>();
        }
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? "").SelectMany(JoinedSummaries))
        {
            var refs = CitationSupportChecker.ReferencesIn(sentence);
            if (refs.Count != 1) { End(); last = null; continue; }
            if (last == refs[0]) End();
            current.Add(sentence);
            last = refs[0];
        }
        End();
        return runs;
    }

    private static readonly Regex JoinAfterMarker = new(@"(?<=\[\d+\])\s*(?:,\s*and|;\s*(?:and\s+)?)\s+", RegexOptions.Compiled);

    private static readonly Regex ComparingWord = new(
        @"\b(?:whereas|while|but|unlike|both|similar(?:ly)?|likewise|also|too|than|compar\w*|contrast\w*|consistent\w*|agree\w*|differ\w*|however|same|confirm\w*|contradict\w*|in\s+line\s+with)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<string> JoinedSummaries(string sentence)
    {
        if (ComparingWord.IsMatch(sentence)) return new[] { sentence };
        var clauses = JoinAfterMarker.Split(sentence).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        if (clauses.Count < 2) return new[] { sentence };
        var cited = clauses.Select(CitationSupportChecker.ReferencesIn).ToList();
        bool summaries = cited.All(r => r.Count == 1) && cited.Select(r => r[0]).Distinct().Count() == clauses.Count;
        return summaries ? clauses : new[] { sentence };
    }

    public static string? AcrossStudiesProblem(string? text, WritingProfile profile)
    {
        var runs = OneStudyRuns(text);
        if (runs.Count == 0) return null;
        static string Shown(string s) => s.Length <= 120 ? s : s[..117] + "...";
        var run = runs[0];
        return $"{run.Count} sentences in a row each report one different {profile.Source} (\"{Shown(run[0])}\" to \"{Shown(run[^1])}\"), so the subsection summarises the {profile.Sources} one by one. " +
               $"Start with the finding the {profile.Sources} share, then show which support it, qualify it or contradict it, and name the likely reason when the evidence shows one.";
    }

    public static Func<string?, string?> SendBackOnce(Func<string?, string?> check)
    {
        bool sent = false;
        return text =>
        {
            if (sent || check(text) is not { } problem) return null;
            sent = true;
            return problem;
        };
    }
}
