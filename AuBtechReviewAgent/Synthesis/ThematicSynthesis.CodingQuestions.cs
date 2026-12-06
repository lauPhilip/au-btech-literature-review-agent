using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The research questions and eligibility criteria in the coding prompt (#430). The coding saw only the objective, so a
// code that bore on a research question could be dropped as "not bearing on the objective". The prompt parts carry the
// aim, the task's wording, the rules and the answer field; a finding's research question is shown to the coding model
// ("" when it bears on none), the questions a code names are checked and put in canonical form in question order, and
// an unusable one is rejected with the reason. Without research questions every part is empty and the coding prompt is
// as before.
public static partial class ThematicSynthesis
{
    private static (string Aim, string BearsOn, string Rules, string Field) CodingQuestionPrompt(string objective, IReadOnlyList<string> questions, string criteria)
    {
        string aim = ReviewWriter.AimBlock(objective, questions);
        if (questions.Count == 0) return (aim, "", "", "");
        if (!string.IsNullOrWhiteSpace(criteria))
            aim += $"\nELIGIBILITY CRITERIA (every study below met them and was included):\n{criteria.Trim()}";
        var ids = questions.Select((_, i) => ReviewWriter.QuestionId(i)).ToList();
        string rules = $"""

            - Name the research questions each code bears on in "questions" (e.g. ["{ids[0]}"]), or [] when it bears on none. A code that bears on a research question bears on the objective: never leave it out.{(string.IsNullOrWhiteSpace(criteria) ? "" : " Never call a study off-topic: every study met the eligibility criteria above.")}
            """;
        return (aim, " or on any of the research questions", rules, ",\"questions\":[\"RQ1\"]");
    }

    private static string QuestionTag(EvidencedValue finding) =>
        finding.Question is { } q && q != StudyExtractor.NoQuestion ? $" [{q}]" : "";

    private static string? CodeQuestionProblem(IEnumerable<(int Ref, List<string>? Questions)> codes, IReadOnlyList<string> questions)
    {
        if (questions.Count == 0) return null;
        var ids = questions.Select((_, i) => ReviewWriter.QuestionId(i)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (reference, named) in codes)
        {
            var unknown = (named ?? new()).Select(q => q.Trim()).Where(q => !ids.Contains(q)).ToList();
            if (unknown.Count > 0)
                return $"study {reference} names unknown research questions ({string.Join(", ", unknown)}); use only {string.Join(", ", ids)}, or [].";
        }
        return null;
    }

    private static List<string>? CodeQuestions(List<string>? named, IReadOnlyList<string> questions)
    {
        if (questions.Count == 0) return null;
        var given = (named ?? new()).Select(q => q.Trim().ToUpperInvariant()).ToHashSet();
        return questions.Select((_, i) => ReviewWriter.QuestionId(i)).Where(given.Contains).ToList();
    }
}
