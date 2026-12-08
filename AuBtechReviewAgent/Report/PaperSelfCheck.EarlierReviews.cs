using System.Linq;

namespace AuBtechReviewAgent;

// Check 13 of the paper's self-check (issue #850): whether the discussion sets the findings against the earlier reviews
// the run included. A study that is itself a review of other studies (SecondaryStudy) is evidence of a different kind:
// the discussion should say how this review's findings agree or disagree with it, naming it as an earlier review. The
// check is a note when the discussion cites none of them: it looks only for a citation of any of them in the discussion,
// and the writer's prompt carries the rule. It is a fault when the protocol's exclusion criteria leave out secondary
// studies (SecondaryExcludedBy, the criterion that says so) and the run still included one (issue #1138): such a study
// came in against the protocol, often through a screening disagreement.
public static partial class PaperSelfCheck
{
    public static PaperCheck EarlierReviewsCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "earlier-reviews",
            Title = "Earlier reviews",
            Explanation = "A study that is itself a review of other studies is an earlier review. A discussion should say how this review's findings agree or disagree with the earlier reviews the run included, " +
                "naming them as earlier reviews and not as primary evidence. The check looks for a citation of any of them in the discussion; with no secondary study in the run, it passes. " +
                "When the protocol excludes secondary studies, an included one is a fault: it came in against the protocol.",
        };
        var secondary = input.SecondaryStudies;
        if (secondary.Count == 0)
        {
            check.Summary = "The run included no secondary study, so there is no earlier review to set the findings against.";
            return check;
        }
        if (input.SecondaryExcludedBy is { Length: > 0 } criterion)
        {
            string reviews = RefList(secondary.Keys.OrderBy(r => r));
            check.Outcome = CheckOutcome.Fault;
            check.Summary = $"The protocol excludes secondary studies, yet the run included {Plural(secondary.Count, "secondary study", "secondary studies")} ({reviews}).";
            check.Evidence.Add(new("Exclusion criteria", "exclusionCriteria", Short(criterion),
                $"{reviews} {(secondary.Count == 1 ? "is a review" : "are reviews")} of other studies, which this criterion excludes, so {(secondary.Count == 1 ? "it" : "they")} should not have been included."));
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
