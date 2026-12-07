using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The rule on references per sentence for the answers to the research questions (issue #1127). In the benchmark runs of
// 7 December 2026 an answer left the discussion call with a sentence that cited four references: the rule was the last
// of the soft checks there, which share one budget of send-backs, and a sentence still over it after the last try was
// split in code only where it had clauses to split at ("... [6, 8, 9], with the advantage diminishing ..." had none).
// Now an answer with a sentence over the rule is sent back on every try but the last, after the hard checks and before
// the soft ones, outside their budget (WithAnswerLoad). On the last try the sentence is split at its clauses as before
// (ReviewWriter.CitationSplit.cs). Answers that still break the rule are not kept from the call (AnswersKept), so no
// answer sentence leaves a writing step with more than MaxReferencesPerSentence references: the discussion keeps its
// text and the closing call writes the answers; answers the closing call cannot keep either are left to the module,
// which for a systematic review assembles them in code from the verified findings, one reference to a sentence
// (AnswersFromEvidence). Each send-back and each answer set not kept is written to the run's writing notes.
public static partial class ReviewWriter
{
    public static string? AnswerLoadProblem(IReadOnlyList<string>? answers) =>
        (answers ?? Array.Empty<string>()).Select((t, i) => CitationLoadProblem(t, part: $"answer {i + 1}")).FirstOrDefault(p => p != null);

    public static TryValidator<T> WithAnswerLoad<T>(TryValidator<T> guarded, Func<T, string?> hard, Func<T, IReadOnlyList<string>?> answers,
        string step, Action<string>? note) =>
        (answer, lastTry) =>
        {
            if (lastTry || hard(answer) != null || AnswerLoadProblem(answers(answer)) is not { } load) return guarded(answer, lastTry);
            note?.Invoke($"The {step} was sent back for citing too many references in one sentence: {load}");
            return load;
        };

    public static bool AnswersKept(IReadOnlyList<string>? answers, string step, Action<string>? note)
    {
        if (AnswerLoadProblem(answers) is not { } load) return true;
        note?.Invoke($"The answers from the {step} were not kept, because a sentence still breaks the rule on references per sentence after every try and could not be split at its clauses: {load}");
        return false;
    }
}
