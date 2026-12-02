using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// Synthesis across studies, not one summary after another (issue #846). A theme that goes "Smith found ... Jones found
/// ... Lee reported ..." is a summary: a reader of a review expects to be told where the studies agree, where they
/// differ and what might explain the difference. The prompt asks for the finding first (<see cref="AcrossStudiesRule"/>);
/// code finds a run of <see cref="ListingRunSentences"/> or more sentences that each cite one study, a different one from
/// the sentence before, and sends the theme back once. The rule is narrower than <see cref="ListingProblem"/>, which
/// judges only large themes by a share of their sentences; this one judges any theme by a run in a row.
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>A run of this many sentences or more, each on one different study, is a walk through the studies.</summary>
    public const int ListingRunSentences = 4;

    /// <summary>The theme prompt's rule to lead with the finding across studies, then the studies that support, qualify or contradict it.</summary>
    public static string AcrossStudiesRule(WritingProfile profile) =>
        $"Lead each paragraph with the finding across the {profile.Sources}, then give the {profile.Sources} that support it, qualify it or contradict it. " +
        $"Where {profile.Sources} disagree, name a likely reason only when the evidence above shows one (design, setting, population or year), and otherwise say that the evidence does not explain the difference. " +
        $"Do not walk through the {profile.Sources} one at a time (\"one found ... another found ... a third reported ...\"): that is a summary, not a synthesis. " +
        $"Code sends back a run of {ListingRunSentences} or more sentences that each cite one different {profile.Source}.";

    /// <summary>
    /// The runs of <see cref="ListingRunSentences"/> or more consecutive sentences that each cite exactly one study, a
    /// different one from the sentence before. A sentence with two or more studies is a comparison and ends a run. A
    /// sentence with no citation also ends a run, on purpose: it is most often the writer's own link between findings
    /// ("This differs because ..."), which is what a synthesis needs, and a list rarely has one; counting it as part of
    /// the run would flag a theme that does compare. A sentence on the same study as the one before does not count as a
    /// different one: it ends the run and starts a new one, so a study told in two sentences is not a list. Public for unit tests.
    /// </summary>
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
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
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

    /// <summary>Why a theme walks through its studies one at a time, or null; the first run is quoted. Public for unit tests.</summary>
    public static string? AcrossStudiesProblem(string? text, WritingProfile profile)
    {
        var runs = OneStudyRuns(text);
        if (runs.Count == 0) return null;
        static string Shown(string s) => s.Length <= 120 ? s : s[..117] + "...";
        var run = runs[0];
        return $"{run.Count} sentences in a row each report one different {profile.Source} (\"{Shown(run[0])}\" to \"{Shown(run[^1])}\"), so the subsection summarises the {profile.Sources} one by one. " +
               $"Start with the finding the {profile.Sources} share, then show which support it, qualify it or contradict it, and name the likely reason when the evidence shows one.";
    }

    /// <summary>A check that returns its problem the first time only, so a theme is sent back once for it and then kept.</summary>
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
