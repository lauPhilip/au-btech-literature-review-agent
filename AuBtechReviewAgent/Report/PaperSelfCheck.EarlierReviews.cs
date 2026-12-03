using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// Check 13 (issue #850): whether the discussion sets the findings against the earlier reviews the run included. A study that
/// is itself a review of other studies (<see cref="SecondaryStudy"/>) is evidence of a different kind: the discussion should
/// say how this review's findings agree or disagree with it, naming it as an earlier review. The check is a note, never a
/// fault: it looks only for a citation of any of them in the discussion, and the writer's prompt carries the rule.
/// </summary>
public static partial class PaperSelfCheck
{
    /// <summary>Check 13: the run found secondary studies and the discussion cites none of them.</summary>
    public static PaperCheck EarlierReviewsCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "earlier-reviews",
            Title = "Earlier reviews",
            Explanation = "A study that is itself a review of other studies is an earlier review. A discussion should say how this review's findings agree or disagree with the earlier reviews the run included, " +
                "naming them as earlier reviews and not as primary evidence. The check looks for a citation of any of them in the discussion; with no secondary study in the run, it passes.",
        };
        var secondary = input.SecondaryStudies;
        if (secondary.Count == 0)
        {
            check.Summary = "The run included no secondary study, so there is no earlier review to set the findings against.";
            return check;
        }
        var discussion = input.Of(PaperPartKind.Discussion).FirstOrDefault();
        if (discussion == null || IsEmpty(discussion.Text) || HoldsItsFailureNotice(discussion.Text, "discussion"))
        {
            check.Summary = "There is no discussion to read; the parts check says so.";
            return check;
        }
        var cited = CitationSupportChecker.ReferencesIn(discussion.Text).Distinct().Where(secondary.ContainsKey).OrderBy(r => r).ToList();
        string named = RefList(secondary.Keys.OrderBy(r => r));
        if (cited.Count > 0)
        {
            check.Summary = $"The discussion cites {cited.Count} of the run's {Plural(secondary.Count, "earlier review", "earlier reviews")} ({RefList(cited)}).";
            return check;
        }
        check.Outcome = CheckOutcome.Note;
        check.Summary = $"The run included {Plural(secondary.Count, "secondary study", "secondary studies")} ({named}), and the discussion cites none of them.";
        check.Evidence.Add(new(discussion.Name, discussion.Field, Short(discussion.Text),
            $"The earlier {(secondary.Count == 1 ? "review" : "reviews")} {named} {(secondary.Count == 1 ? "is" : "are")} not cited here, so the discussion does not say how this review's findings agree or disagree with {(secondary.Count == 1 ? "it" : "them")}."));
        return check;
    }
}
