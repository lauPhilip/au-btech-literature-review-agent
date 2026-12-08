using System.Linq;

namespace AuBtechReviewAgent;

// Check 11 of the paper's self-check (issue #846): whether the themes compare their studies or only list them, as a run
// of sentences that each report one different study. It is a note and never a fault: such a run can be the right way to
// set out four separate designs, and the writer already sent such a theme back once before keeping it. The rule is the
// writer's (ReviewWriter.OneStudyRuns), so the check and the send-back agree on what a list is; since #1185 that rule
// also counts a sentence that only joins single-study summaries with "and" as its clauses.
public static partial class PaperSelfCheck
{
    public static PaperCheck SynthesisCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "synthesis",
            Title = "Synthesis across studies",
            Explanation = $"A theme should tell a reader where the {input.Sources} agree, where they differ and what might explain it, not summarise one {input.Source} after another. " +
                $"A theme is listed when {ReviewWriter.ListingRunSentences} or more sentences in a row each cite one {input.Source}, a different one from the sentence before. " +
                $"A sentence with no citation, or one that cites two or more {input.Sources}, ends such a run, unless it only joins one-{input.Source} summaries with \"and\" and compares nothing: then each part counts. A list can be right for a few separate designs, so this is a note, not a fault.",
        };
        var themes = input.Of(PaperPartKind.Theme).Where(p => !IsEmpty(p.Text)).ToList();
        foreach (var part in themes)
            if (ReviewWriter.OneStudyRuns(part.Text) is { Count: > 0 } runs)
                check.Evidence.Add(new(part.Name, part.Field, Short(runs[0][0]),
                    $"{Plural(runs.Sum(r => r.Count), "sentence", "sentences")} in {Plural(runs.Count, "run", "runs")} of {ReviewWriter.ListingRunSentences} or more, each citing one different {input.Source}."));
        check.Outcome = check.Evidence.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Note;
        check.Summary = themes.Count == 0 ? "The paper has no theme to read."
            : check.Evidence.Count == 0 ? $"None of {Plural(themes.Count, "theme", "themes")} walks through its {input.Sources} one at a time."
            : $"{check.Evidence.Count} of {Plural(themes.Count, "theme", "themes")} only list{(check.Evidence.Count == 1 ? "s" : "")} {input.Sources} one at a time.";
        return check;
    }
}
