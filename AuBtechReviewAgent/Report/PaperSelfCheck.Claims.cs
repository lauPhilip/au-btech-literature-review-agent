using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// Check 12 (issue #847): whether the answers and the conclusion claim no more than the certainty of their evidence. An
/// answer rated low or very low may not say "show", "demonstrate", "prove", "establish" or "cause"; a moderate one may
/// not say "prove" or "establish". The conclusion reads every answer, so it is held to the weakest. The verbs and their
/// exceptions are the writer's (<see cref="ReviewWriter.StrongVerbSentences"/>), so the check and the send-back agree. It is
/// a note, never a fault: the writer already sent such a text back once before keeping it.
/// </summary>
public static partial class PaperSelfCheck
{
    /// <summary>Check 12: sentences of the answers and the conclusion whose verb is stronger than their certainty.</summary>
    public static PaperCheck ClaimStrengthCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "claim-strength",
            Title = "Claim strength",
            Explanation = "Words carry a claim's strength: \"shows\" or \"proves\" claims more than \"suggests\" or \"is associated with\". " +
                "An answer rated low or very low certainty should not say show, demonstrate, prove, establish or cause, and a moderate one should not say prove or establish. " +
                "The conclusion is held to the weakest answer. A verb about the paper itself (\"the table shows\"), a negated one or one inside a quote does not count.",
        };
        var rated = input.Questions.Where(q => !string.IsNullOrWhiteSpace(q.Certainty)).ToList();
        if (rated.Count == 0)
        {
            check.Outcome = CheckOutcome.Pass;
            check.Summary = "No answer has a certainty rating, so there is nothing to hold the verbs to.";
            return check;
        }
        foreach (var question in rated)
        {
            var part = input.Of(PaperPartKind.Answer).FirstOrDefault(p => p.Field == "researchAnswer" + question.Id[2..]);
            Add(check, part, question.Certainty);
        }
        string? weakest = ReviewWriter.LowestLevel(rated.Select(q => new AnswerCertainty(q.Id, q.Certainty)).ToList());
        Add(check, input.Of(PaperPartKind.Conclusion).FirstOrDefault(), weakest);
        check.Outcome = check.Evidence.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Note;
        check.Summary = check.Evidence.Count == 0
            ? $"No answer or conclusion claims more than its certainty ({Plural(rated.Count, "rated answer", "rated answers")})."
            : $"{Plural(check.Evidence.Count, "sentence uses", "sentences use")} a verb stronger than the certainty of its evidence.";
        return check;
    }

    private static void Add(PaperCheck check, PaperPart? part, string? level)
    {
        if (part == null || IsEmpty(part.Text) || level == null) return;
        foreach (var (sentence, verb) in ReviewWriter.StrongVerbSentences(part.Text, level))
            check.Evidence.Add(new(part.Name, part.Field, Short(sentence), $"Says \"{verb}\", but the evidence is rated {level.Trim()} certainty."));
    }
}
